# Viv.Nana

消息与异步事件层。基于 Wolverine，对外提供三种事件通道：跨进程 MQ（`NanaEvent`）、进程内本地队列（`NanaLocalEvent`）、以及配套的 Saga 持久化与 MQTT 设备接入。
与写库需要原子时的事件走 `Viv.Outbox`（事务性发件箱 / Inbox），Nana 核心不负责消息落地与补发；Saga 状态另由 EF 存在独立 saga 库。

**目录**：[定位与边界](#1-定位与边界) · [代码结构](#2-代码结构) · [三条事件通道](#3-三条事件通道) ·
[发送](#4-发送) · [消费](#5-消费) · [本地队列与本地总线](#6-本地队列与本地总线) ·
[Saga](#7-saga) · [MQTT](#8-mqtt) · [配置](#9-配置) · [接入](#10-接入) ·
[可观测性](#11-可观测性) · [常见坑](#12-常见坑) · [测试](#13-测试)

---

## 1. 定位与边界

**做**：跨进程事件发布与消费（RabbitMQ / Pulsar）、进程内本地队列、消费锁与重试编排、
Saga 状态持久化、MQTT 设备接入。

**不做**：

| 不做的事 | 原因 |
|---|---|
| 不与数据库事务绑定 | 那是 `IVivOutbox`（`Viv.Outbox`）的职责：入队与业务写同事务、后台投递器发出 |
| 不存消息 / 不做消息补发 | MQ 是 at-most 投递视角下的通道，离线补数据靠发件箱表或业务库；Kinna 也只记水位 |
| 不定义业务 topic / 机器标识 | MQTT 只封装连接、发布、订阅机制，topic 结构与载荷归业务 |
| 不维护消息顺序 | 同一队列内的顺序只在单消费者、单并行时成立；默认配置为吞吐优化会打散 |
| 不做业务幂等 | 框架只提供消费锁、`MessageId` 去重与可选 Inbox；业务键仍需调用方自拼 |

Saga 使用 Wolverine 原生模型（`saga 类本身 = 持久化状态`），Nana 只负责 EF 映射、建表与连接配置。

---

## 2. 代码结构

```
Viv.Nana/
├── Options/         NanaOptions、RabbitMqOptions、PulsarOptions、MqttOptions
├── Core/            发布器（NanaEventPublisher）、Wolverine 装配（AddVivWolverine）、VivRequeueException
├── Transport/       传输适配层：INanaTransport、NanaTransportFactory、RabbitMq/、Pulsar/
├── Local/           本地队列事件：NanaLocalEvent、本地发布器 / 消费者
├── Saga/            VivSagaState、VivSagaDbContext、VivSagaTableCreator
├── Mqtt/            IMqttClientService、MqttConnection、订阅表、topic 匹配
├── NanaEnvelope.cs  信封（MessageId / Context / DelaySecond / ReDeliverCount / CreatedAt）
├── VivConsumer.cs   跨进程消费者基类
├── ConsumerTopology.cs / NanaConsumerAttribute.cs
└── NanaMetrics.cs
```

| 类型 | 职责 | 生命周期 |
|---|---|---|
| `IVivEventPublisher` → `NanaEventPublisher` | 发跨进程事件（直接发 / 延迟 / 信封原样重发） | Scoped |
| `IVivLocalEventPublisher` → `NanaLocalEventPublisher` | 发进程内本地队列事件 | Scoped |
| `VivConsumer<T>` | 跨进程消费者基类：上下文水合、消费锁、工作单元、本地事件分发 | Wolverine handler（Scoped） |
| `VivLocalConsumer<T>` | 本地队列消费者：同上但不取 Redis 锁、无延迟重投 | Wolverine handler（Scoped） |
| `INanaTransport` | 把拓扑语义翻译成具体 MQ 的 Wolverine 端点（RabbitMQ / Pulsar 各一份） | 注册期一次性 |
| `NanaRegister` | 队列 / 订阅 / 消费锁 Key 的命名规则与实例标识 | 静态 |
| `VivSagaDbContext` / `VivSagaState` | Saga EF 持久化与状态基类 | DbContext Scoped |
| `IMqttClientService` → `MqttConnection` | MQTT 连接、发布、订阅（ManagedClient 自动重连） | Singleton |

三条通道的发布器 / 消费者都是 Scoped：与 `IMomoDbContext`、`IVivContext` 同作用域才能把消费上下文和事务对齐。

---

## 3. 三条事件通道

| 基类 | 发布入口 | 传输 | 语义 |
|---|---|---|---|
| `NanaEvent` | `IVivEventPublisher` / `IVivOutbox` | 跨进程 MQ：RabbitMQ fanout / Pulsar topic | 跨进程异步；要跟业务写同生共死走 Outbox |
| `NanaLocalEvent` | `IVivLocalEventPublisher` | Wolverine 本地队列 `{Name}LocalQueue` | 进程内**点对点**、独立 DI 作用域，与数据库事务无关 |
| `LocalEvent`（`Viv.Contracts.Events`） | `IVivLocalEventBus` | 进程内内存队列（同作用域） | 同作用域同步语义，业务成功后才 `Flush` |

- `NanaLocalEvent` 是 `NanaEvent` 的**平行根**，绝不继承 `NanaEvent`（会同时发 MQ 与本地队列）。
- `LocalEvent` 与它的总线实现在 `Viv.Engine/LocalEvents`，不在 Nana；两条通道互不引用。
- 完整链路（含 Outbox 入队、投递器、Inbox、消费锁细节）见 [docs/mq-flow.md](../../../docs/mq-flow.md)。

---

## 4. 发送

```csharp
// 直接发（在请求/消费上下文里：信封自动带 Context 快照与 HolderId）
await _publisher.PublishAsync(new OrderPaidEvent { OrderId = id });

// 延迟 / 原信封重投
await _publisher.PublishDelayAsync(TimeSpan.FromSeconds(30), new OrderPaidEvent { OrderId = id });
```

- `NanaEnvelope<T>`：`MessageId`（`IdMagic.NextId()` 自动生成）、`Content`、`Context`（`IVivContext.GetRawSnapshot()?.Clone()`；`HolderId` 为空时用 `VivCallContext.HolderId` 补）、`CreatedAt`、`DelaySecond`、`ReDeliverCount`。`NanaEvent.DeliverySource` 记录来源（`Direct` / `Outbox` / `Job`）。
- 返回值：`content` 为 null 返回 `false`；传输失败包装 `VivConnectionException`（`RabbitMq` / `Pulsar`）抛出。
- 命名（`NanaRegister`，去掉 `Event` 后缀，如 `OrderPaidEvent → OrderPaid`）：

| | RabbitMQ | Pulsar |
|---|---|---|
| 事件目的地 | `{Event}Exchange`（fanout 交换机） | `persistent://{tenant}/{namespace}/{Event}Topic` |
| 服务订阅 | `{Event}Queue.{ServiceName}` / PerInstance 追加 `.{InstanceId}` | `{Event}Subscription.{ServiceName}` / PerInstance 追加 `.{InstanceId}` |
| 延迟投递 | Wolverine 原生调度（无存储时重启丢失） | `DeliveryOptions.ScheduleDelay`（DeliverAfter） |

- Pulsar 的目标命名空间由 `IPulsarTenantRouter` 按信封上下文解析（`PulsarOptions.Routes` 静态规则 → 兜底 `Tenant`/`Namespace`，或自定义 `TenantRouter`）；发布必须走 `EndpointFor(topic)`，无目标的 `PublishAsync` 会把消息扇出到所有目标。
- **信封原样重发**：`PublishEnvelopeAsync(envelope)` / `PublishDelayAsync(delay, envelope)` 不重新生成 `MessageId`、不重新盖 `HolderId`，保留重投计数。Outbox 投递与 `VivConsumer.RedeliverAsync` 只用这两个入口。

---

## 5. 消费

注册：在 `NanaOptions.ConsumerTypes`（`FilterTypeOptions` 扫描范围）里包含消费者类，`AddVivWolverine` 会 `Discovery.IncludeType` 并按其泛型参数 `VivConsumer<T>` 的 `T` 建监听端点。

```csharp
public sealed class OrderPaidConsumer : VivConsumer<OrderPaidEvent>
{
    public OrderPaidConsumer(VivConsumerDependency dependency) : base(dependency) { }

    public override async Task<SubscribeResult> ReceiveMessageAsync(NanaEnvelope<OrderPaidEvent> envelope, CancellationToken ct)
    {
        // 上下文已由基类水合（IVivContext / VivCallContext.HolderId）
        return SubscribeResult.Success();
    }
}
```

### 5.1 `HandleAsync` 顺序

1. 信封 / 内容为空直接返回。
2. **上下文水合**：`Context` 非空且 `!IsEmpty()` → `IVivContext.SetSnapshot(Context)`；`holderId = Context.HolderId ?? MessageId.ToString()` → `VivCallContext.SetHolderId`。Momo 的租户过滤依赖这里。
3. **消费锁**（注入了 `IDistributedLock` 才走）：
   - Key 默认 `nana:{ServiceName}:{EventType}:{MessageId}`（`GetConsumeLockKey` 可覆写为业务粒度，返回 `null` 表示不加锁）；
   - 过期默认 5 分钟（`GetConsumeLockTime`），非正数会被挡回默认值并记 Warning；
   - 非重入取锁失败 → `IsLockHeldAsync` 二次裁决：真被持有则 ACK 丢弃；未被持有 / 检查失败则抛 `DistributedLockException` 交 Wolverine 重试；
   - `finally` 释放锁，释放失败只记日志。
4. **工作单元**：消费类或 `ReceiveMessageAsync` 标 `[VivUnitOfWork]` 时由 `ConsumerUnitOfWork` 显式开事务，成功才提交，失败/重投/异常回滚；构造期 `EnsureAvailable` 检查 `IVivUnitOfWork`，标了特性却没配数据库直接构造失败。
5. **结果**：`Success()` → 提交；`Failed(IsRequeue: true)` 或抛 `VivRequeueException` → 全局重试；`Failed(IsRequeue: false)` → 只记 Error，ACK 丢弃。业务异常直接冒泡，走同一重试策略。
6. **`finally`**：`succeeded ? IVivLocalEventBus.FlushAsync(CancellationToken.None) : Discard()`（必须排在 `_context.Clear()` 之前）；`IVivContext.Clear()`；`VivCallContext.ClearHolderId()`（只清 holder，traceId 留给外层请求清）。

全局失败策略（`AddVivWolverine`）：`OnException<Exception>().RetryWithCooldown(指数退避, 5s 起、封顶 60s、0~30% 抖动).Then.MoveToErrorQueue()`，重试次数取 `NanaOptions.RetryCount`（默认 3）。

### 5.2 拓扑与 `[NanaConsumer]`

| 属性 | 默认 | 说明 |
|---|---|---|
| `Topology` | `Shared` | 同服务多副本共享队列/订阅、竞争消费；`PerInstance` 每实例一条，fanout 复制 N 份 |
| `ConsumerCount` | 1 | RabbitMQ `ListenerCount`；>1 丢失队列内顺序；Pulsar 无此概念，配了启动期抛 |
| `PrefetchCount` | 20 | RabbitMQ basic.qos / Pulsar `ReceiverQueueSize`；崩溃时最多重投 `ConsumerCount × PrefetchCount` |
| `MaximumParallelMessages` | 12（Wolverine 默认） | 端点并行度；`PerInstance` 固定 1 |

- RabbitMQ：`Shared` 为 quorum 持久队列；`PerInstance` 为 classic / 非持久 / auto-delete、单监听单并行，队列名带 `.{InstanceId}`。
- Pulsar：`Shared` 为 Shared 订阅且关闭时保留游标（`UnsubscribeOnClose(false)`）；`PerInstance` 为独立 Shared 订阅、`Latest` 起收、关闭退订、单并行。
- `InstanceId` 优先级：`NanaOptions.InstanceId` → `POD_NAME` → `HOSTNAME` → `{MachineName}-{ProcessId}`（净化 ASCII，截 64 字符）。
- `PerInstance` 必须覆写 `GetConsumeLockKey` 返回 `null`：否则 N 个副本抢同一把锁，只有一份执行；同时不能设 `ConsumerCount` / `MaximumParallelMessages`（启动期抛）。

### 5.3 延迟重投与去重

- `RedeliverAsync(envelope, delay)`：`ReDeliverCount >= RetryCount` 丢弃；否则计数 +1、`DelaySecond` 写入原信封经 MQ 延迟投递，原消息 ACK。传输失败抛异常（原消息未 ACK，由 Wolverine 重试）。
- 去重三件套：Redis 消费锁（同服务多副本只进一次）、`MessageId`（Outbox 重投靠它认同一件事）、可选 `IVivInbox`（`Viv.Outbox`，与业务写同事务的幂等表，`msg:` 消息级 / `biz:` 业务级）。业务键幂等仍需调用方自拼。

---

## 6. 本地队列与本地总线

### 6.1 本地队列（`NanaLocalEvent`）

- `IVivLocalEventPublisher.PublishAsync` → `NanaLocalEnvelope<T>`（同样携带 `Context` 快照）→ Wolverine `LocalQueue`（`{Name}LocalQueue`）；`PublishDelayAsync` 走 `ScheduleAsync`（纯内存，进程重启丢失）。
- `VivLocalConsumer<T>`：与 `VivConsumer<T>` 平行，**不取 Redis 锁、无 `RedeliverAsync`**；上下文水合、`[VivUnitOfWork]`、`finally` 的 Flush/Discard 语义与跨进程消费者一致。
- 注册期会记录无消费者的本地事件（`NanaRegister.OrphanLocalEvents`），首次构造发布器时打 Warning 列表。
- 点对点：一个本地事件一个消费者；要触发多个反应改用本地总线。

### 6.2 本地总线（`LocalEvent`，实现位于 `Viv.Engine`）

- `IVivLocalEventBus`（Scoped）内存 FIFO：`Pending → Draining → Done`，单次 `FlushAsync` 最多 5 轮（防递归死循环），处理器同作用域、能拿 `IVivContext`。
- 触发点：HTTP 走 `LocalEventFlushFilterAttribute`（失败信封也 Discard），非 MVC 走 `LocalEventFlushMiddleware`；`VivConsumer` / `VivLocalConsumer` 在 `finally` 里调用。
- 处理器异常直接冒泡（本地事件属于主业务流）；`Dispose` 时发现未 Flush 的队列只记 Warning，后台任务用 `IVivLocalEventScope`。

---

## 7. Saga

- 状态基类 `VivSagaState : Wolverine.Saga`（自带 `AppId`、`SubjectId`、并发令牌 `Version`）。
- 约定：子类用一个属性标 `[SagaIdentity]` 作关联键（EF 不会自动推断主键）；一个子类一张表，表名 `SqlMagic.For(source).ToPhysical("Saga_{类名}")`（SqlServer：`Saga_OrderSaga`；PostgreSQL：`saga_order_saga`）。
- 启用条件：配置 `NanaOptions.SagaConnectionString` 且扫描到 `VivSagaState` 子类；`RegisterNana` 用 `AddDbContextWithWolverineIntegration<VivSagaDbContext>` 注册（不能换普通 `AddDbContext`，否则 saga 会静默退回内存实现），并配 `UseEntityFrameworkCoreTransactions(TransactionMiddlewareMode.Lightweight)`。
- 建表：启动宿主 `VivSagaTableInitializer` 调 `VivSagaTableCreator.EnsureTablesAsync`，只补缺失的表（复用 Momo 的 `SchemaSynchronizer` 生成 DDL，不做 ALTER / DROP）。漏了这步第一条消息会以「对象名无效」进死信。

---

## 8. MQTT

与 MQ 互不影响，配置节点 `VivOptions:MqttOption` 存在且启用时由 `MqttRegister.AddVivMqtt` 装配。

- `IMqttClientService`（Singleton，实现 `MqttConnection`，基于 MQTTnet ManagedClient）：`PublishJsonAsync` / `PublishAsync` / `SubscribeAsync`；断线重连与待发缓冲交给 ManagedClient，`PendingMessages` 可查看积压；连接失败不阻塞启动。
- `SubscribeAsync(topicFilter, sharedGroup, handler)`：`sharedGroup` 为空 = 每实例各收一份（fanout）；给了值 = `$share/{group}/` 共享订阅，多实例只处理一次。回调返回的 `IDisposable` 释放即退订；重复订阅同一过滤器直接抛。
- 投递按真实 topic 与 `TopicFilter` 匹配（`+` / `#` 通配，`$` 系统主题不被通配符匹配），处理器异常只记日志不影响连接；框架不解释 topic 与载荷的业务含义。
- 指标见 §11；`MqttOptions` 控制 Host/Port/TLS/ClientId/协议版本（默认 3.1.1）/KeepAlive/QoS/重连间隔/待发上限等。

---

## 9. 配置

`VivOptions:NanaOption`（`NanaOptions`；节点缺失或模块关闭则不装）：

| 项 | 默认 | 说明 |
|---|---|---|
| `IsEnabled` | `true` | 关掉后 MQ 发布订阅与 Saga 都不装；Outbox 投递器因此会在注册期报错 |
| `Provider` | `RabbitMq` | `RabbitMq` / `Pulsar` |
| `RabbitMq` | Host=localhost, Port=5672, guest/guest, VirtualHost=/ | `BuildUri` 统一生成 AMQP URI（用户名密码转义），Wolverine 与健康检查共用 |
| `Pulsar` | ServiceUrl=`pulsar://localhost:6650`, Tenant=public, Namespace=default | `AdminUrl` 非空时启动期校验目标命名空间存在；`Routes` 静态映射（`AppId`/`SubjectId`）；`TenantRouter` 自定义路由；`AuthToken` 可选 |
| `RetryCount` | 3 | 消费失败重试次数 / `RedeliverAsync` 上限 |
| `InstanceId` | null | `PerInstance` 地址最后一段；不配自动推导 |
| `ConsumerTypes` | `[]` | 消费者扫描规则集合（程序集 + 命名空间 + 类名后缀等） |
| `SagaDatabaseSource` | `PostgreSQL` | Saga 库类型（SqlServer / PostgreSQL） |
| `SagaConnectionString` | null | 不配则不启用 Saga |

传输拓扑在注册期定死：交换机/队列、topic/订阅、并行度、预取等只看启动时配置，运行期改配置不会改变已建端点。

---

## 10. 接入

`AddViv` 在 `NanaOption` 存在时自动注册（`RegisterNana`），业务不用再调注册方法。

1. 定义事件：`public sealed class OrderPaidEvent : NanaEvent { public long OrderId { get; set; } }`（放 `Viv.EventContracts`）。
2. 定义消费者：继承 `VivConsumer<OrderPaidEvent>`，构造透传 `VivConsumerDependency`，实现 `ReceiveMessageAsync`。
3. 把消费者所在程序集/命名空间加进 `NanaOptions.ConsumerTypes`（参照 `DIOptions` 的写法）。
4. 需要与写库原子：改注入 `IVivOutbox`，在 `IMomoDbContext.ExecuteInTransactionAsync` 内 `EnqueueAsync`（见 [docs/mq-flow.md](../../../docs/mq-flow.md)）。

本地队列同理，事件继承 `NanaLocalEvent`、消费者继承 `VivLocalConsumer<T>`；注意它仍要从同一个 `ConsumerTypes` 扫到。

---

## 11. 可观测性

Meter 名 **`Viv.Nana`**（Aspire ServiceDefaults 自动挂 OTel）：

| 指标 | 标签 | 说明 |
|---|---|---|
| `viv.nana.published` / `viv.nana.publish.duration` | `event.type` | 发布次数与耗时（ms） |
| `viv.nana.consumed` / `viv.nana.consume.duration` | `event.type` | 消费次数与耗时（ms，仅成功消费记在成功路径） |
| `viv.nana.mqtt.published` / `received` | `mqtt.root` | MQTT 收/发计数（只取 topic 第一段，避免机器 Id 炸标签） |
| `viv.nana.mqtt.errors` | `reason` | `connect` / `publish` / `subscribe` / `handler` |

- 发布 span：`mq.publish`，`ActivityKind.Producer`，标签 `event`、可选 `delay.ms`；有监听者时才创建。
- 健康检查：`NanaHealthChecks.Create(options)` 按 Provider 返回 `rabbitmq` 或 `pulsar`；MQTT 为 `mqtt`（由 Engine 在 `MqttOption` 启用时挂 `ready` 标签）。Saga 不单独探活。

---

## 12. 常见坑

- **本地队列事件继承了 `NanaEvent`**：发布时 MQ 和本地队列各发一份，编译期无任何提示。
- **`PerInstance` 忘记把 `GetConsumeLockKey` 覆写为 `null`**：多个副本抢同一把锁，只有一个处理；Pulsar 配 `ConsumerCount` / `PerInstance` 配并行参数启动期直接抛。
- **队列名 / 订阅名撞了**：`InstanceId` 不能用 `EnvOption.MachineId`（配置常量，多副本会撞）；注册期会记录广播地址名，两副本相同即说明撞名。
- **Pulsar 失败路径**：未配置原生 DLQ 时 `MoveToErrorQueue` 只记日志后丢消息，上线前要在真实 broker 核对；`AdminUrl` 不配则启动期不做命名空间校验。
- **RabbitMQ 连接健康检查「假红」**：`RabbitMqOptions.BuildUri` 同时被 Wolverine 与健康检查使用，不能各写一套连接串。
- **标了 `[VivUnitOfWork]` 却没配数据库**：消费者构造即失败（不是运行到一半才裸奔）。
- **`ServiceLocationPolicy.NotAllowed`**：Wolverine 生成代码默认禁服务定位；`IVivLocalEventBus` / `IVivUnitOfWork` / `IVivInbox`（以及 Engine 补的 `IVivOutbox`）已在白名单，新消费者若依赖其它 internal 实现，会全部进死信且异常会点名缺的类型。
- **延迟消息**：RabbitMQ / 本地队列的延迟依赖内存或 broker 调度，进程重启可能丢；需要可靠延迟用发件箱 + 定时补偿或业务表。
- **`NanaOptions.IsEnabled = false`**：Saga 与 MQ 一起不装；只想关某一个请分别看 `NanaOption` 与 `OutboxOption` 的门控。

---

## 13. 测试

`src/Test/Viv.Nana.Tests`（含 `MqttTests`、`VivConsumerTests`、`NanaEventPublisherTests`、`Pulsar*`、`RabbitIntegrationTests`、`VivSaga*` 等）与 `src/Test/Viv.Outbox.Tests`（发件箱 / Inbox / 投递器）。
集成测试按需起容器（`DockerFactAttribute`）；`InternalsVisibleTo` 打开了 `Viv.Nana.Tests`。
