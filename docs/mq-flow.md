# MQ 事件链路（发送 / 消费）

消息层是 `Viv.Nana`（传输子模块：`Viv.Nana.RabbitMq` / `Viv.Nana.Pulsar`，经 Wolverine 落地）+ `Viv.Skirk.Outbox` / `Viv.Skirk.Inbox`（事务性发件箱 / 收件箱）。
文档先给全貌，再拆「发送 → Outbox → 消费 → 去重」四段。本地队列 / 本地总线见 §7。

## 1. 三条事件通道

| 基类 | 发布入口 | 传输 | 语义 |
|---|---|---|---|
| `NanaEvent` | `IVivEventPublisher` 或 `IVivOutbox` | 跨进程 MQ（fanout：每服务一份） | 跨进程异步；要跟写库原子就走 Outbox |
| `NanaLocalEvent` | `IVivLocalEventPublisher` | Wolverine 本地队列（`{Name}LocalQueue`） | 进程内点对点、独立 DI 作用域，**与数据库事务无关** |
| `LocalEvent`（`Viv.Contracts.Abstractions.Events`） | `IVivLocalEventBus`（`Viv.Contracts.Abstractions`） | 进程内内存队列（同作用域） | 同作用域同步语义，业务成功后才 `Flush` |

> `NanaLocalEvent` 是 `NanaEvent` 的平行根，**绝不能继承 `NanaEvent`** —— 否则同一事件会双发（MQ + 本地队列）。

## 2. 发送（直接发）

```mermaid
sequenceDiagram
    autonumber
    participant B as 业务代码
    participant P as NanaEventPublisher
    participant W as Wolverine IMessageBus
    participant MQ as RabbitMQ / Pulsar

    B->>P: PublishAsync(evt) / PublishDelayAsync(delay, evt)
    P->>P: new NanaEnvelope{ MessageId=IdMagic.NextId(), Content, Context=SnapshotWithHolder }
    P->>P: StartActivity("mq.publish", Producer, tags: event[, delay.ms])
    alt Pulsar
        P->>MQ: IPulsarTenantRouter 按 Context 选 namespace → EndpointFor(topic).SendAsync / ScheduleDelay
    else RabbitMQ
        P->>MQ: bus.PublishAsync / bus.ScheduleAsync → {Event}Exchange (fanout)
    end
```

- `NanaEnvelope<T>`：`MessageId`（自动生成，消费锁去重键）、`Context`（`IVivContext.GetRawSnapshot()?.Clone()`；`HolderId` 为空时用 `VivCallContext.HolderId` 补）、`CreatedAt`、`DelaySecond`、`ReDeliverCount`。
- 发送规则在注册期定好（`AddVivWolverine`）：扫全部 `NanaEvent` 子类，RabbitMQ 每个事件 `{Event}Exchange` fanout 交换机；Pulsar 每个租户目标 `persistent://{tenant}/{namespace}/{Event}Topic`。RabbitMQ 发布走按类型静态路由；Pulsar 必须用 `EndpointFor(topic)` 指定目标（无目标 `PublishAsync` 会扇出到所有目标）。
- 失败处理：`content` 为空返回 `false`；传输异常包装为 `VivConnectionException`（`VivConnType.RabbitMQ / Pulsar`）抛出。
- 延迟消息：RabbitMQ 走 Wolverine 原生调度（无消息存储时进程重启即丢）；Pulsar 用 `DeliveryOptions.ScheduleDelay`（DeliverAfter）。

### 信封原样重发

`PublishEnvelopeAsync(envelope)` / `PublishDelayAsync(delay, envelope)` 用于**重投**：不重新生成 `MessageId`、不重新盖 `HolderId`、保留 `ReDeliverCount` / `Context`。Outbox 投递和 `VivConsumer.RedeliverAsync` 只走这两个口，避免换掉消费端去重键。

## 3. Outbox（与业务写同事务）

```mermaid
sequenceDiagram
    autonumber
    participant B as 业务代码
    participant DB as IMomoDbContext 事务
    participant O as OutboxStore
    participant W as OutboxDispatcher / Worker
    participant MQ as MQ

    B->>DB: ExecuteInTransactionAsync { 写业务 + outbox.EnqueueAsync(evt) }
    O->>O: 校验 IsInTransaction（不在事务直接抛）
    O->>DB: INSERT VivOutboxMessage(Status=Pending, Payload=envelope JSON, ...)
    O->>O: OutboxCommitObserver.MarkPending()
    DB-->>B: COMMIT（OnCommitted）
    O->>W: OutboxCommitObserver.OnCommitted → OutboxSignal.Notify（合并唤醒）
    W->>DB: 释放过期租约 → ClaimBatch(Pending/到期, LeaseUntil)
    W->>MQ: 按 EventType 还原 NanaEnvelope<T> → PublishEnvelopeAsync
    W->>DB: MarkSent / MarkPending(退避) / MarkFailed
```

### 3.1 入队（`OutboxStore`，Scoped，与 `IMomoDbContext` 同作用域）

- `EnqueueAsync(evt)`：**必须在事务内**（`_db.IsInTransaction`），否则抛 `InvalidOperationException`；方法自己不代开事务。
- `EnqueueWithoutTransactionAsync(evt)`：唯一例外口子（补偿/离线/重放）。无事务时自动提交、立刻叫醒投递器并记 Warning；若已在事务中，行为与 `EnqueueAsync` 相同。
- 落库内容：`Id`（`IdMagic.NextId`）、`MessageId`、`EventType`（事件 `FullName`，为空回落 `Name`）、`Payload`（`NanaEnvelope<T>` JSON）、`Status = Pending`、`RetryCount = 0`、`NextRetryAt = now`、`OccurredAt`、`TraceId`（与响应体/日志同一个 32 位 hex：优先取 `IVivContext.TraceId`，没有则取 `Activity.Current?.TraceId`）；`Content.DeliverySource = Outbox`。
- 唤醒：只有事务真正提交（Momo `NotifyCommitted` → `ITransactionObserver.OnCommitted`）才 `OutboxSignal.Notify()`；信号容量 1 且 `DropWrite`，一秒多次入队合并成一次唤醒。

### 3.2 投递（`OutboxDispatcher` + `OutboxWorker`）

- `OutboxDispatcher`：`BackgroundService`，仅 `OutboxOption.EnableDispatcher = true` 注册；启动失败按轮询间隔重试；每轮 `RunOnceAsync` 后等 `OutboxSignal`（有信号立刻下一轮，否则等兜底 `PollIntervalSeconds`，默认 30s）。
  - `EnableDispatcher = false` 的宿主（如 API 只写、Worker 投递）没有进程内信号，`PollIntervalSeconds` 会重新变成真实投递延迟上界。
- `OutboxWorker.RunOnceAsync`：
  1. `ReleaseExpiredLeases`：`Processing` 且租约过期的行退回 `Pending`（崩溃恢复）；
  2. 循环 `ClaimBatch`（单批 `BatchSize` 默认 100，原子认领并写 `LeaseUntil = now + LeaseSeconds` 默认 60s）直到认不满一批；
  3. 逐条投递：`OutboxEnvelopeSenderFactory` 按 `EventType` 反解析类型（进程内缓存，支持 `FullName`/AQN）；`OutboxEnvelopeSender<T>` 反序列化信封、把 `envelope.MessageId` 钉回行里的值（防属性初始化器新生成）、`PublishEnvelopeAsync`；
  4. 结果：成功 `MarkSent`；事件类型解析不出 / 正文为空 → 直接 `MarkFailed`；异常 → `RetryCount+1`，退避 `5s × 2^(n-1)` 封顶 60s、0~30% 抖动，`>= MaxRetryCount`（默认 10）置 `Failed`；所有状态变更都带租约校验（租约丢了跳过，避免覆盖后来的认领）；
  5. 清理 `Sent` 且超过 `RetentionDays`（默认 7 天）的行；上报深度指标。
- `OutboxStatus`：`Pending = 0` / `Processing = 1` / `Sent = 2` / `Failed = 3`（数值即库值）。`Failed` 等人工介入，不静默丢。
- 语义：**at-least-once**。租约过期 / 投递器崩溃会重复投递，消费端靠 `MessageId` 去重（见 §5）。

## 4. 消费（`VivConsumer<T>`）

```mermaid
sequenceDiagram
    autonumber
    participant MQ as MQ
    participant W as Wolverine 消费端
    participant C as VivConsumer.HandleAsync
    participant R as Redis 消费锁 / UoW
    participant H as ReceiveMessageAsync

    MQ->>W: 投递 NanaEnvelope<T>（同服务多副本竞争一条队列）
    W->>C: HandleAsync(envelope)
    C->>C: Context 水合 IVivContext；holderId = Context.HolderId ?? MessageId
    C->>R: AcquireLock(nana:{Service}:{Event}:{MessageId}, 5min)
    alt 抢不到锁
        C->>R: IsLockHeldAsync 二次裁决
        Note over C: 真竞争 → ACK 丢弃；锁异常/无法确认 → 抛异常交给 Wolverine 重试
    end
    C->>R: [VivUnitOfWork] 开启事务（提交成功才落）
    C->>H: ReceiveMessageAsync(envelope, ct)
    H-->>C: SubscribeResult
    alt Success
        C->>C: UoW 提交 → 本地总线 Flush → _context.Clear → ClearHolderId
    else Failed(IsRequeue: true)
        C->>W: 抛 VivRequeueException → 指数退避重试（耗尽进 DLQ）
    else Failed(IsRequeue: false)
        C->>C: 记 Error、ACK 丢弃；Discard 本地事件；清上下文
    end
```

### 4.1 注册与拓扑（`NanaOptions.ConsumerTypes` + `AddVivWolverine`）

- 扫描 `ConsumerTypes` 得到的消费者类型 `Discovery.IncludeType` 注册为 Wolverine handler；`[NanaConsumer]` 落端点参数：`Topology`（`Shared` 默认 / `PerInstance`）、`ConsumerCount`、`PrefetchCount`（默认 20）、`MaximumParallelMessages`（默认 12，PerInstance 固定 1）。
- 命名（传输无关部件 `NanaNaming`，各传输地址名 `RabbitMqNaming` / `PulsarNaming`）：去 `Event` 后缀。
  - RabbitMQ：交换机 `{Name}Exchange`（fanout）；队列 `{Name}Queue.{ServiceName}`，Shared 为 quorum 持久队列；PerInstance 追加 `.{InstanceId}`，classic / 非持久 / auto-delete / 单监听单并行。
  - Pulsar：topic `{Name}Topic`；订阅 `{Name}Subscription.{ServiceName}`（Shared，关闭时保留订阅与游标）；PerInstance 追加 `.{InstanceId}`（Shared，Latest 起收，关闭即退订）。
  - `InstanceId` 优先级：`NanaOptions.InstanceId` → `POD_NAME` → `HOSTNAME` → `{MachineName}-{ProcessId}`（净化 ASCII、截 64 字符）。
- `Shared`：同服务多副本共享一条队列/订阅、竞争消费；同服务只执行一次由 `VivConsumer` 的 Redis 锁保证。
- `PerInstance`：每实例一条，消息复制 N 份（Kinna 推播就是这种模式）；**必须覆写 `GetConsumeLockKey` 返回 null**，否则全副本抢同一把锁只有一个能进业务；且不能设 `ConsumerCount` / `MaximumParallelMessages`（启动期抛）。Pulsar 下 `ConsumerCount` 无对应语义，配了也启动期抛。

### 4.2 `HandleAsync` 细节

1. `envelope` / `Content` 为空直接返回。
2. **上下文水合**：`Context` 非空且 `!IsEmpty()` → `_context.SetSnapshot(Context)`；`holderId = Context.HolderId ?? MessageId.ToString()` → `VivCallContext.SetHolderId`。Momo 租户过滤从这里拿到 `SubjectId`。
3. **消费锁**（注入了 `IDistributedLock` 才走）：
   - Key 默认 `nana:{ServiceName}:{EventType}:{MessageId}`（`GetConsumeLockKey` 可覆写为业务粒度；返回 null 表示不加锁）；
   - 过期默认 5 分钟（`GetConsumeLockTime`），非正数会被挡回默认值并记 Warning；Redis 实现在半期自动续期；
   - 非重入取锁失败：`IsLockHeldAsync` 确认确实被持有 → 真竞争，ACK 丢弃；未被持有或检查失败 → 抛 `DistributedLockException` 交 Wolverine 重试；
   - `finally` 释放锁，释放异常只记日志。
4. **工作单元**：消费者类标了 `[VivUnitOfWork]` 时 `ConsumerUnitOfWork` 显式开事务，`ReceiveMessageAsync` 成功才提交，失败/重投/抛异常回滚；构造期 `EnsureAvailable` 检查 `IVivUnitOfWork`，标了却没配数据库直接构造失败。短事务只包写入段，长耗时动作留事务外。
5. **结果处理**：
   - `Success()` → `succeeded = true`；
   - `Failed(IsRequeue: true)` → 抛 `VivRequeueException`，走全局策略 `RetryWithCooldown`（`RetryCount` 默认 3 次，5s 起指数增长、封顶 60s、0~30% 抖动）后 `MoveToErrorQueue`（DLQ）；
   - `Failed(IsRequeue: false)` → 只记 Error，ACK 丢弃不重试；
   - 业务异常直接冒泡给 Wolverine，同样走全局重试策略；
   - 指标 `NanaMetrics.RecordConsume`。
6. **`finally`**：`succeeded ? IVivLocalEventBus.FlushAsync(None) : Discard()`（必须排在 `_context.Clear()` 之前，处理器才拿得到租户）；`_context.Clear()`；`VivCallContext.ClearHolderId()`（只清 holder，traceId 由外层请求清）。

### 4.3 主动延迟重投（`RedeliverAsync`）

- `ReDeliverCount >= NanaOptions.RetryCount` → 返回 `Failed(false, ...)` 丢弃；
- 否则 `ReDeliverCount++`、`DelaySecond = delay`，`PublishDelayAsync(delay, envelope)` **原信封**重投（保留 `MessageId` / `Context` / 计数）；
- 返回 `Success()` 让原消息 ACK（新副本才是重试）；传输失败抛连接异常（原消息未 ACK，由 Wolverine 重试）；入参无效返回 `Failed(false)`。

## 5. 去重与幂等

| 机制 | 键 / 位置 | 说明 |
|---|---|---|
| 消费锁 | Redis `nana:{Service}:{EventType}:{MessageId}` | 同服务多副本 / 多订阅只进一次业务；PerInstance 要主动关掉 |
| Inbox | 表 `(ServiceName, Key)`，Redis 不参与 | 可选、与业务写同事务（Scoped 与 `IMomoDbContext` 同作用域） |
| 业务幂等 | 调用方自拼 | `IVivInbox.TryAcceptAsync(string)`，`biz:` 前缀 |

- `IVivInbox.TryAcceptAsync(envelope.MessageId)` 是消息级去重（`msg:` 前缀）；`TryAcceptAsync(string)` 是业务级（`biz:` 前缀，防数值业务键与 `MessageId` 撞行）。
- 只要配了 `DatabaseOption` 就注册 Inbox（不要求 `InboxOption` 节点）；`InboxDispatcher` 按 `InboxOptions` 清理：默认保留 7 天、批量 1000、间隔 60 分钟；保留期就是去重窗口，删掉后重投会被当新消息。
- Outbox at-least-once + 消费锁 + Inbox 共同覆盖「重复投递」；业务键仍需自己保证幂等。

## 6. 本地事件

### 6.1 本地队列（`NanaLocalEvent`）

- `IVivLocalEventPublisher.PublishAsync` → `NanaLocalEnvelope<T>`（同样 `Context = SnapshotWithHolder`）→ Wolverine LocalQueue `{Name}LocalQueue`；延迟用 `_bus.ScheduleAsync`（纯内存调度，进程重启丢失）。
- `VivLocalConsumer<T>`：与 `VivConsumer<T>` 平行、不取 Redis 锁、无 `RedeliverAsync`，同样水合上下文、支持 `[VivUnitOfWork]`、`finally` 里 Flush/Discard 本地总线并清上下文。
- 注册期会扫出无消费者的本地事件（`OrphanLocalEvents`），启动时由发布器打 Warning。

### 6.2 本地总线（`LocalEvent`）

- `IVivLocalEventBus`（Scoped）是内存 FIFO 队列：`Pending → Draining → Done`，`Drain` 最多 5 轮（防递归死循环），处理器同作用域、可拿到 `IVivContext`。
- 触发点：HTTP 走 `LocalEventFlushFilterAttribute`（业务成功/失败信封判定），非 MVC 走 `LocalEventFlushMiddleware`；`VivConsumer` / `VivLocalConsumer` 在 `finally` 里按成功与否 Flush/Discard。处理器抛异常直接冒泡（本地事件属于主业务流）。
- 漏调用的兜底：`Dispose` 只记 Warning；后台任务请用 `IVivLocalEventScope` 包一层。

## 7. 配置

`VivOptions:NanaOption`（`NanaOptions`）：

| 项 | 默认 | 说明 |
|---|---|---|
| `IsEnabled` | `true` | 关掉后 MQ 与 Saga 都不装；Outbox 投递器会因缺 MQ 在注册期报错 |
| `Provider` | `RabbitMq` | `RabbitMq` / `Pulsar` |
| `RabbitMq` / `Pulsar` | 各自默认 | 连接串 / ServiceUrl、AdminUrl、租户路由等 |
| `RetryCount` | 3 | 消费重试次数 / 重投上限 |
| `InstanceId` | null | `PerInstance` 队列名最后一段；不配按 POD_NAME → HOSTNAME → 机器-进程推导 |
| `ConsumerTypes` | `[]` | 消费者扫描范围（`FilterTypeOptions`） |
| `SagaConnectionString` | null | 配了才启用 EF Saga 持久化（`SagaDatabaseSource` 默认 PostgreSQL） |

`VivOptions:OutboxOption`（`OutboxOptions`）：`IsEnabled=true`、`EnableDispatcher=true`、`PollIntervalSeconds=30`、`BatchSize=100`、`MaxRetryCount=10`、`LeaseSeconds=60`、`AutoCreateTable=true`、`RetentionDays=7`。
`VivOptions:InboxOption`（`InboxOptions`）：`RetentionDays=7`、`BatchSize=1000`、`CleanupIntervalMinutes=60`。

启动守卫：`OutboxOption.EnableDispatcher = true` 却未启用 `NanaOption` → 抛；配置了 Outbox 却未启用 `DatabaseOption` → 抛（发件箱要业务主库存）；`Inbox` 仅在启用数据库时注册。Wolverine 服务定位白名单固定放行 `IVivLocalEventBus`、`IVivUnitOfWork`、`IVivInbox`（Engine 额外传 `IVivOutbox`）；新增其它 internal 实现需通过 `extraServiceLocationTypes` 传入。

## 8. 常见坑

- **本地队列事件继承了 `NanaEvent`**：发布时双发（MQ + 本地队列），编译期无提示。
- **`PerInstance` 忘记把 `GetConsumeLockKey` 覆写为 `null`**：N 个副本抢同一把锁，只有一份执行。
- **Outbox 入队没包事务**：直接抛，而不是悄悄落库；确实不该原子用 `EnqueueWithoutTransactionAsync` 并在评审里显式确认。
- **API 写 Outbox、Worker 投递**：进程内信号跨不过去，`PollIntervalSeconds` 是真延迟上界，要单独配小。
- **延迟消息**：`PublishDelayAsync` / 本地 `ScheduleAsync` 都依赖内存或 broker 调度；进程重启 / 无存储时可能丢。
- **Pulsar 失败路径**：未配置原生 DLQ 时 `MoveToErrorQueue` 只记日志后丢消息，上线前需要在真实 broker 核对。
- **`ServiceLocationPolicy.NotAllowed`**：新消费者的 internal 依赖不在白名单里 → 该消息全部进死信，异常会点名缺哪个类型。

## 9. 相关文件

| 角色 | 文件 |
|---|---|
| 信封 / 事件基类 | `src/Banshee/Viv.Nana.Abstractions/NanaEnvelope.cs`、`NanaEvent.cs`、`SubscribeResult.cs`、`ConsumerTopology.cs`、`NanaConsumerAttribute.cs`、`NanaNaming.cs` |
| 发布 | `src/Banshee/Viv.Nana.Abstractions/IVivEventPublisher.cs`、`src/Banshee/Viv.Nana/Core/NanaEventPublisher.cs` |
| 传输适配 | `src/Banshee/Viv.Nana.Abstractions/Transport/INanaTransport.cs`、`NanaTransportCatalog.cs`、`src/Banshee/Viv.Nana.RabbitMq/RabbitMqTransportAdapter.cs`、`src/Banshee/Viv.Nana.Pulsar/PulsarTransportAdapter.cs` |
| 注册 / 拓扑 / 重试 | `src/Banshee/Viv.Nana/NanaRegister.cs`、`Core/VivWolverineConfigurationExtensions.cs` |
| 消费 | `src/Banshee/Viv.Nana/VivConsumer.cs`、`VivConsumerDependency.cs`、`ConsumerUnitOfWork.cs`、`src/Banshee/Viv.Nana.Abstractions/Core/VivRequeueException.cs` |
| 本地事件 | `src/Banshee/Viv.Nana/Local/*`、`src/Banshee/Viv.Engine/LocalEvents/*` |
| Outbox | `src/Banshee/Viv.Skirk.Outbox/IVivOutbox.cs`、`Core/OutboxStore.cs`、`OutboxCommitObserver.cs`、`OutboxSignal.cs`、`OutboxDispatcher.cs`、`OutboxWorker.cs`、`OutboxRepository.cs`、`OutboxEnvelopeSenderFactory.cs`、`Core/IOutboxEnvelopeSender.cs` |
| Inbox | `src/Banshee/Viv.Skirk.Inbox/Core/InboxStore.cs`、`InboxRepository.cs`、`InboxRegister.cs`、`Options/InboxOptions.cs` |
| 装配 | `src/Banshee/Viv.Engine/VivRegister.cs`（`RegisterNana` / `RegisterOutbox` / `RegisterInbox`） |
| 测试 | `src/Test/Viv.Skirk.Tests/*`（发件箱 / Inbox）、`src/Test/Viv.Nana.Tests/*` |
