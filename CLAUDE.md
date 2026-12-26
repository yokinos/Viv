# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Run

```bash
# Build the entire solution
dotnet build

# Run the Aspire AppHost (orchestrator that launches all services)
dotnet run --project src/Vivian/Viv.Aspire/Viv.Aspire.AppHost

# Run a specific API
dotnet run --project src/Vivian/Viv.Apex.Api

# Run a specific Worker
dotnet run --project src/Vivian/Viv.Apex.Worker
```

## Architecture

The solution splits into two top-level namespaces: **Banshee** (framework) and **Vivian** (application). A third namespace, **Test** (`src/Test/`), holds per-project unit tests. CLI tooling lives in `Viv.Cli`.

---

### Banshee — the Viv framework (`src/Banshee/`)

表格只作索引，细节见下方各项目小节。

| Project | Role |
|---|---|
| `Viv.Contracts` | 契约门面：引用 Abstractions，并保留特性 / 异常 / `VivCallContext` / `LockKeyMagic` / `VivTracing` / `VivHeaderContract` / `VivRequestToken` |
| `Viv.Contracts.Abstractions` | 枚举、接口、签名模型 / Options / 本地事件 |
| `Viv.Delusion` | 通用工具库：类型扫描、容错映射、加密、扩展方法 |
| `Viv.Aoi` | DI 桥：`VivLocator` + 内置 IOC 容器 `Paradox` |
| `Viv.Engine` | 核心装配中心：配置绑定、`AddViv`、Worker / 桌面宿主、本地事件总线、工作单元、指标读取 |
| `Viv.Engine.Abstractions` | 响应信封、`FailDetector`、`VivRunDefine`、`EnvOptions`；Core / Elysia 只引这一层 |
| `Viv.Engine.Hosting` | API 宿主：`AddVivApi` / 中间件 / 过滤器 / SSE / JWT / 限流特性 |
| `Viv.Engine.Http` | Hosting 与 Gateway 共享的 HTTP 层：请求追踪 / 启动页中间件、`RequestTokenResolver`、`DefaultVivContextProvider`、CORS、JWT 验签注册、转发头、Aspire 服务发现、限流配置模型与清单 |
| `Viv.Engine.Gateway` | 网关宿主：YARP 路由、网关限流运行时（只引 `Viv.Engine.Http`，不引 `Viv.Engine.Hosting`） |
| `Viv.Log` | 日志后端：Serilog / no-op，Seq 集成 |
| `Viv.Momo` | 数据库访问层：EF Core + Dapper 混合、读写分离、审计、建表、读过滤器、缓存基类、指标 |
| `Viv.Momo.SqlServer` | SQL Server 方言、EF provider、T-SQL 分页解析 |
| `Viv.Momo.PostgreSQL` | PostgreSQL 方言与 EF provider |
| `Viv.Nana` | 消息：跨进程事件 + 进程内本地队列两条线；发布器 / 消费者运行时、健康检查分派 |
| `Viv.Nana.Abstractions` | Nana 契约层：事件 / 信封 / 发布器接口、`NanaConsumerAttribute` / `ConsumerTopology`、`INanaTransport` / `INanaEnvelopeSender` / `NanaTransportCatalog` / `DefaultEnvelopeSender`、配置 POCO、`NanaNaming`（核心与传输都只引它） |
| `Viv.Nana.RabbitMq` | RabbitMQ 传输适配器、命名 `RabbitMqNaming`、URI 拼装与健康检查 |
| `Viv.Nana.Pulsar` | Pulsar 传输适配器、租户路由、命名 `PulsarNaming`、命名空间校验 |
| `Viv.Nana.Mqtt` | MQTT 设备接入（不引用 `Viv.Nana`） |
| `Viv.Nana.Saga` | Saga 状态、EF 映射、建表与 Wolverine EF 接线 |
| `Viv.Skirk` | 发件箱 / Inbox / 异步任务门面，引用下面三个子模块 |
| `Viv.Skirk.Outbox` | 发件箱：事务性投递（命名空间 `Viv.Skirk.Outbox`） |
| `Viv.Skirk.Inbox` | Inbox：消费幂等 |
| `Viv.Skirk.AsyncTask` | 异步任务：入队、认领执行、进度、取消 |
| `Viv.Redis` | 缓存、分布式锁、多库路由 |
| `Viv.Sandrone` | 云集成：JWT、S3、AI；内部按 Jwt / S3 / Ai / Context / Cache 分目录，不拆项目 |
| `Viv.Keke` | 服务间通信：HTTP 客户端与身份头 |
| `Viv.Keke.Grpc` | 框架级 gRPC 宿主与客户端拦截器 |
| `Viv.Keke.MagicOnion` | MagicOnion 服务端 / 客户端过滤器 |
| `Viv.Clockwork` | 后台调度：TickerQ 集成 |
| `Viv.Cli` | CLI 框架：REPL + 命令发现 + 输出工具 |
| `Viv.Odette` | 源生成器基类库 |
| `Viv.Kinna` | 长连接推送框架（IM 通用能力） |
| `Viv.Kinna.Abstractions` | Kinna 契约层：会话/端口/配置/推送计划/传输接入口 |
| `Viv.Kinna.Hosting` | 程序集级装配：给一个装配类型，自动扫描 Hub 并装齐核心 + 传输 + 端口 |
| `Viv.Kinna.SignalR` | SignalR 传输：Hub 基类、发送器、端点映射 |
| `Viv.Kinna.WebSockets` | 原生 WebSocket 端点、连接表与分流发送器 |

#### `Viv.Contracts` — 共享契约

门面项目，引用 `Viv.Contracts.Abstractions`。枚举、接口和签名类型在 Abstractions；特性与异常在本项目。`IVivContextProvider` 在 `Viv.Engine.Http`（签名带 `HttpContext`）。`VivJwtKeys` 在 `Viv.Sandrone/Jwt/`。**AI 契约例外**：`IAiClientFactory` / `AiModelProfile` 命名空间是 `Viv.Contracts.Abstractions(.Options)`，但实体在 `Viv.Sandrone/Ai/`（依赖 MEAI `IChatClient`，不让零包依赖的 Abstractions 引入 `Microsoft.Extensions.AI`），见 `Viv.Sandrone` 节。

Base interfaces (`IVivContext`, `IDependency`) and shared enums；**本地事件契约** `IVivLocalEventBus` / `IVivLocalEventScope` / `LocalEvent`（空标记基类）/ `IVivLocalEventHandler<TEvent>` / `LocalEventHandler<TEvent>`（零 Nana 依赖，业务 Core 直接引它写处理器）；**分布式锁契约** `IDistributedLock` —— 6 个方法的锁标识**统一是 `object key`**（不再有 `string lockKey` / `object key` 之分）：传 `string` 原样作 Redis Key（前缀调用方自己拼），其余类型由 **`LockKeyMagic`（同项目根，全仓唯一的锁 Key 生成处）** 归一化成 `lock:{...}`；段数固定的 Key 走 `LockKeyMagic.Join(prefix, parts)`（消费锁的 `nana:a:b:42` 就是它拼的，不是匿名对象 —— 对象那条路按属性名字母序拼，改个属性名就换了把锁）；**数据过滤器开关** `IDataFilter` + `IDataFilterScope`（泛型，标识是**过滤器类本身**：`Disable<SoftDeletedFilter>()` 放行已软删除的行、`Disable<TenantDataFilter>()` 跨租户读；一次关多条用 `Scope()`；实现落在 `Viv.Momo`，见 `### 读过滤器`）；**指标读取契约** `IVivMeter` + `VivMeterSnapshot`（实现落在 `Viv.Engine/Metrics/`，见 `### 指标读取（IVivMeter）`）

#### `Viv.Delusion` — 通用工具库

Utility library — `TypeScanMagic` (assembly type scanning), `SafeMapper`（容错转换入口：失败返回默认值不抛异常；基础类型/枚举/日期/JSON 自己转，自定义类型与集合转交 `EmitMapper` / `ExpressionMapper`，后者表达式目录树版本默认关闭）；映射的另一条路是 `Riok.Mapperly`（编译期源生成，见 `Viv.Herta.Core/Mapping/`），两者分工：字段固定的用 Mapperly，类型不确定/外部脏数据的用 SafeMapper；encryption, common extensions

#### `Viv.Aoi` — DI 桥与内置容器

DI bridge — `VivLocator` wraps both MS DI and Autofac `ILifetimeScope`; static service resolution for non-injection scenarios；另有 **`Paradox/` 内置轻量 IOC 容器**（`IVivContainer` / `IVivScope` / `VivContainer`：Singleton/Scoped/Transient 三生命周期、构造注入 + 工厂注册、循环依赖检测、`IDisposable`/`IAsyncDisposable` 自动释放；容器本体实现 `IServiceProvider` 那四个接口，可传 fallback 桥接宿主容器，另有适配器 `ServiceProviderVivContainer` 补 `IServiceScopeFactory` —— 见 `### Paradox（内置 IOC 容器）`。
**与 `VivLocator` 那条 MS DI + Autofac 的路互不相干**，是个自足的独立容器）。
**移动注意**：它原先住在 `Viv.Delusion`，而 `Viv.Delusion` 被 `Viv.Contracts` 引用、等于全仓每个项目都跟着带一份；搬进 `Viv.Aoi` 后能看到它的只有 Engine / Log / Redis / Sandrone。
**本项目从零依赖变成显式引一条 `Microsoft.Extensions.DependencyInjection.Abstractions`** —— 那几个接口经 `Viv.Contracts` 传递过来也能编译，但那是别人的依赖链说了算

#### `Viv.Engine` — 核心装配中心

**Core wiring hub** — `VivConfigLoader` 是 `VivOptions` 的全进程唯一绑定入口（`Load` 绑 IConfiguration 并写静态快照，`AddVivConfig` 再注册进 DI 并返回那份 `VivOptions`）；`VivRegister` wires every Banshee subsystem into DI via `AddViv()`; Worker / 桌面宿主仍从本项目启动（`AddVivWorker` / `VivAppBuilder`）。API 一行启动在 `Viv.Engine.Hosting`（`AddVivApi` / `RunVivApi`），网关在 `Viv.Engine.Gateway`（`AddVivGateway` / `RunVivGateway`）。响应信封、`FailDetector`、`VivRunDefine` 在 `Viv.Engine.Abstractions`，命名空间也是 `Viv.Engine.Abstractions`。**本地事件总线实现** `LocalEvents/`（`LocalEventBus` / `LocalEventHandlerInvoker<T>` / `LocalEventRegistration` / `LocalEventScope`）+ 两个触发点 `LocalEventFlushFilterAttribute`、`LocalEventFlushMiddleware`（触发点在 Hosting，总线在 Engine）。
⚠️ **目录／命名空间是复数 `LocalEvents`**：事件基类叫 `LocalEvent`，若目录同名，`Viv.Engine.LocalEvent` 这个命名空间会在 `Viv.Engine` 里把类型 `LocalEvent` 遮住，`LocalEvent` 一律解析成命名空间（CS0118，实测踩过）；**指标读取** `Metrics/VivMeter.cs`（常驻 `MeterListener` 收账，见 `### 指标读取（IVivMeter）`）

#### `Viv.Log` — 日志后端

Logging — Serilog or no-op backend, configurable per `LogType`; Seq integration

#### `Viv.Momo` — 数据库访问层

Database — `IMomoDbContext` backed by **EF Core + Dapper** hybrid; read/write connection routing via `EFAppContext`; supports PostgreSQL and SQL Server；**实体审计**（`ICreatedAt` / `ICreatedBy` / `IUpdatedAt` / `IUpdatedBy` 四个单字段能力接口，逐个 opt-in，由 `MomoDatabase` 自动盖章，见 `### Entity audit`）；**建表 DDL**（`Sync/SchemaSynchronizer` 按实体生成 CREATE/ALTER，双方言，见 `### Schema sync`）；**读过滤器**（`DataFilter/` —— `IMomoDataFilter` 抽象 + `TenantDataFilter`/`SoftDeletedFilter` 两条实现 + `MomoDataFilters.All` 静态清单；EF 全局查询过滤器与框架自有按主键 SQL 两处都遍历清单，加过滤器只写类、不改框架。
`IDataFilter.Disable<TFilter>()` 逐条放行，见 `### 读过滤器`）；**缓存基类** `Base/DataAccessCacheBase<T>`（Cache-Aside，8 个业务仓储继承）—— **锁走 `IDistributedLock`，缓存读写走 `IRedisService`**，两条路径 Redis 故障都 catch 后回源数据库（锁那侧 Redis 故障被包成 `DistributedLockException`，得单独接一次）；取锁用 `AcquireLockWithRetryAsync` 并把参数压到 `maxRetryCount: 3, baseDelay/maxDelay: 20ms`（用默认的 5 次指数退避 = 约 3 秒，缓存击穿场景等不起））；**指标** `MomoMetrics`（Meter `Viv.Momo`，查询耗时 / 慢查询 / 库失败 / `EFMaxCount` 分流）+ **慢查询日志**（阈值 `DatabaseOptions.SlowQueryThresholdMs`，默认 1000，0 = 关），见 `### 慢查询与指标`；**链路追踪** span 走 `VivTracing`（`QueryTelemetry.Record` 一处覆盖 EF + Dapper），见 `### 链路追踪（自建 span）`

#### `Viv.Nana` — 消息

Messaging — **两条平行的线**：① 跨进程 `NanaEvent` + `IVivEventPublisher` / `NanaEventPublisher` / `VivConsumer<T>`（Wolverine + 可切换 MQ 传输：RabbitMQ / Pulsar，由传输适配器落地 fanout 语义）② 进程内本地队列 `NanaLocalEvent` + `IVivLocalEventPublisher` / `NanaLocalEventPublisher` / `VivLocalConsumer<T>`（Wolverine local queue，点对点，两族互不引用）；**Saga** 见下；**链路追踪** 发布侧 span 走 `VivTracing`（`NanaEventPublisher` 四个方法发 `mq.publish`，消费侧由 Wolverine 自带源），见 `### 链路追踪（自建 span）`

**Saga**：`VivSagaState`（基类，`AppId` / `SubjectId`）+ `VivSagaDbContext`（**一个子类一张表**，表名取 `dialect.ToPhysical("Saga_{类名}")` —— SqlServer 是 `Saga_OrderSaga`、PostgreSQL 是 `saga_order_saga`；PG 的 `Quote` 不加引号，留驼峰会被折叠成小写、EF 按原名就找不到）+ `VivSagaTableCreator`（复用 `SchemaSynchronizer` 只补缺失的表，由 `VivSagaTableInitializer` 在启动时调用；EF 的 `ToTable` 只是映射，**不建表**）。`Saga.Version` 在 `OnModelCreating` 里标成并发令牌（普通 `int`，**不是 RowVersion**，递增由 Wolverine 负责）。

⚠️ **两处还没接通**，接业务前必须先处理：
1. `AddVivWolverine` 只配了 `UseEntityFrameworkCoreTransactions(Lightweight)` + `Discovery.IncludeType`，**没有 `AddDbContextWithWolverineIntegration<VivSagaDbContext>`** —— 按 Wolverine 的机制这会让 saga 存储退化到内存，重启丢状态且不报警。
2. `OrderSaga` 是示例骨架：全仓没有任何地方发布 `OrderSubmitted` / `StockReserved` / `PaymentCompleted` / `CancelOrder`；`Handle(StockReserved)` 是空实现，没有超时、没有乱序与阶段守卫。

#### `Viv.Skirk` — 发件箱、Inbox 与异步任务

门面项目 `Viv.Skirk` 引用 `Viv.Skirk.Outbox` / `Viv.Skirk.Inbox` / `Viv.Skirk.AsyncTask`。Engine 只引门面。实现命名空间分别是 `Viv.Skirk.Outbox` / `Viv.Skirk.Inbox` / `Viv.Skirk.AsyncTask`；嵌入 SQL 资源名保持 `Viv.Outbox.Sql.*`（由各 csproj 的 `LogicalName` 显式钉住，不随程序集名变）。

**发件箱（事务性消息投递）+ Inbox（消费端幂等）** — `IVivOutbox` / `OutboxStore`（Scoped，入队走 `ExecuteSqlAsync` 并入业务事务）+ `OutboxDispatcher`/`OutboxWorker`（后台投递，原子认领）+ 手写 SQL（**一次都不经过 EF**，表 `VivOutboxMessage`）。
解决「写库 + 发消息」不原子：**写和待发消息进同一个本地事务**，投递交给后台。
**入队必须在事务里，这是运行期硬断言**：`OutboxStore.EnqueueAsync` 第一件事是查 `IMomoDbContext.IsInTransaction`，不在事务里直接抛 `InvalidOperationException`，不再「照样返回 true」。理由：发件箱唯一的价值是「业务写与入队同时成立」，而这个保证完全由调用方开的事务提供；漏包事务的结果是「消息已落库、事件永不投递」，返回值看不出区别，只能等对账。断言只**验证不代劳** —— `OutboxStore` 连业务写在哪都不知道。需要不入事务地投递时别绕过它，改用 `IVivEventPublisher` / `IVivLocalEventPublisher`。
Inbox 侧 `IVivInbox` / `InboxStore`（表 `VivInboxMessage`，消息级去重与业务级幂等两族键）+ `InboxDispatcher`（按保留期清理，独立循环）。
发件箱表另存 `TraceId` / `RequestTraceId` 两列溯源（投递器在后台作用域重建不出入队时的语境，只能入队时存）。
**发件箱不发自建 span** —— 见下

#### `Viv.Redis` — 缓存与分布式锁

Redis cache — `IRedisService` with pluggable DB allocation (`DbSelectorType`)。
访问失败抛 `VivConnectionException(Redis)`（API 过滤器 `-502`，客户端只回固定文案）；`DataAccessCacheBase` 读路径 catch 后回源数据库，**取锁也走 catch 后回源**（见 `Viv.Momo` 行）。
写仍抛。
锁续期后台任务仍只记日志后停止；**指标** `RedisMetrics`（Meter `Viv.Redis`，9 件：命令耗时 / 失败 / 连接断连 / 缓存命中 / 回源 / 取锁耗时 / 续期停转 / 释锁失败，见 `### 慢查询与指标`；**链路追踪** span 走 `VivTracing`，发在 4 个 `ExecuteRedis*` 收口上，见 `### 链路追踪（自建 span）`）

#### `Viv.Sandrone` — 云集成

Cloud integrations — JWT `ITokenService`/`JwtTokenService`（RS256）、S3 `IS3Service`/`VivS3Service`、AI `AiClientFactory`。不拆子项目，目录为 `Jwt/`、`S3/`、`Ai/`、`Context/`、`Cache/`，命名空间一般是 `Viv.Sandrone.Impl`。`VivJwtKeys` 也在 `Jwt/`。二维码与 Excel 已迁到 `Viv.Elysia/Magic/`。

> **命名空间例外（刻意保留，不要「修」）**：`Ai/AiModelProfile.cs`、`Ai/IAiClientFactory.cs` 沿用 `Viv.Contracts.Abstractions.Options` / `Viv.Contracts.Abstractions`。原因是它们依赖 MEAI 的 `IChatClient`，若搬进 `Viv.Contracts.Abstractions` 就必须给这个纯契约工程加 `Microsoft.Extensions.AI` 包；为保持 Abstractions 零包依赖，接受命名空间与工程名不一致。另有 `Jwt/VivJwtKeys.cs` 命名空间为 `Viv.Contracts.Models`（供 Sandrone / Hosting / SignGate 共用）。

#### `Viv.Keke` — 服务间通信

Service-to-service communication + **框架级 gRPC 宿主**（`Viv.Keke.Grpc`）— HTTP + gRPC 客户端 `VivGrpcInterceptor`/`AddVivGrpcClient`（支持服务发现；注入 x-viv-* 含 holder-id 并纳入签名）、服务端 `VivGrpcServerInterceptor`（验签后水合 `IVivContext` 并 `SetHolderId`）/`AddVivGrpcServer`/`AddVivGrpcKestrel`/`VivGrpcDiscovery`（自动发现 `[BindServiceMethod]` 实现类 + 注册 + 反射映射；REST + gRPC 分端口，见下）

#### `Viv.Clockwork` — 后台调度

Background scheduling — `TickerQ` integration for cron/interval job execution with dashboard；**任务基类** `VivTickerJobBase`（子类 `[TickerFunction]` 入口走受保护的 `RunAsync`）+ `VivTickerJob.RunAsync`：只硬校验开工前已有租户或系统租户快照。
**不再包 `IVivLocalEventScope`** —— 定时任务默认只写库（工作单元）或发 MQ（发件箱），本地事件由需要它的任务自己注入作用域

#### `Viv.Cli` — CLI 框架

**CLI framework** — `VivCliHost` (REPL loop + Spectre.Console.Cli `CommandApp`); `[VivCommand]` auto-discovery; built-in `Cmd_Clear`; `Out` (formatted output) and `InputMagic` (interactive input) utilities；**命令走宿主容器**（`ScanCommands` 把命令类型写进宿主的 `IServiceCollection`，`CliTypeResolver` 从宿主 provider 开作用域解析，**一个命令一个作用域**；`new VivCliHost(options, services)` → `StartAsync` 之后 `UseContainer(provider)`，见 `### CLI commands (Viv.Cli)`）。
只依赖 `Microsoft.Extensions.DependencyInjection.Abstractions`，**不认识 Autofac**

#### `Viv.Odette` — 源生成器基类库

**Source generator base library** — `VivSourceGenerator<TInfo>`（增量管线基类：候选筛选→语义提取→Collect→产出，异常兜底诊断）、`VivAttributeGenerator<TAttribute,TInfo>`（特性驱动基类，按全名匹配特性）、`SourceBuilder`（缩进/using 去重/auto-generated 头）、`SourceGenHelpers`（特性参数读取/标识符清理/字符串转义）。
具体生成器标注 `[Generator]` 并继承基类，挂载到目标项目 `<ProjectReference OutputItemType="Analyzer">`

#### `Viv.Kinna` — 长连接推送框架

**长连接推送框架层**（IM 通用能力，从 `Viv.Herta.Link` 抽出，拆四个工程：`Viv.Kinna.Abstractions` 契约层 / `Viv.Kinna` 传输无关运行时 / `Viv.Kinna.SignalR` + `Viv.Kinna.WebSockets` 传输模块 / `Viv.Kinna.Hosting` 程序集级装配；前四个只依赖 ContractsAbstractions 互不引用，`Hosting` 汇总三者提供 `AddKinnaFromAssembly<TMarker>()`——扫描装配类型所在程序集里 `KinnaHubBase<Self>` 自闭合的 Hub，逐个固定按 `AddKinna → AddKinnaSignalR → AddKinnaWebSockets → AddKinnaPusher` 装齐、按选项把 `IKinnaIdentityResolver<>`/`IKinnaAdmission<>` 开放泛型闭合到每个 Hub，并由 `KinnaAssemblyPortGuard` 启动期对「漏继承基类（告警）/漏配身份解析/准入仍是默认 `KinnaIdentityAdmission<>`（拒绝启动，除非 `AllowDefaultAdmission=true`）」兜底；新增 Hub 只写 Hub 类 + 配置项，宿主不改代码；`Hosting` 不被核心/传输/Engine 引用）— `Viv.Kinna.Abstractions/`（`Connections/` 的 `IKinnaSession<THub>`、`IKinnaClientSender`、`IKinnaTransport<THub>`、`IKinnaHubCatalog`、`IKinnaEndpointMapper`、`IKinnaConnectionPool`、`IKinnaConnectionCoordinator<THub>`、`KinnaConnectionInfo`；`Options/` 的 `KinnaOptions`/`KinnaModuleOptions`/`IKinnaHubOptions<THub>`；`Dispatch/` 的 `KinnaPushPlan`/`IKinnaPusher`/`IKinnaMessageDispatcher`；`Ports/` 全部端口；`Contracts/` 协议契约）、`Viv.Kinna/`（传输无关运行时：`KinnaSession`、`KinnaConnectionPool`、`KinnaConnectionCoordinator`、`KinnaConnectionLeaseSweeper`/`KinnaKickSubscriber`/`KinnaRouteSubscriber`/`KinnaRegistrationGate`/`KinnaSweepClock`/`KinnaUplinkLimiter`、`KinnaMessageDispatcher`/`KinnaPushExecutor`/`KinnaPusherScanner`、`KinnaMetrics`（Meter `Viv.Kinna`，指标带 `hub` 标签；`kinna.connections` 另带 `transport` 区分 signalr/websocket）、`Extensions/` 只留 `AddKinna<THub>()`（传输无关装配，sender 链 `NoopKinnaClientSender → 依次 IKinnaTransport<THub>.CreateSender`）、`MapKinnaHubs()`（按 `IKinnaHubCatalog` 遍历已注册 Hub，调各传输的 `IKinnaEndpointMapper`，避免 Add/Map 两处漏写）与 `AddKinnaPusher<THub…>`；**核心不引 SignalR、不反射加载子模块**）、`Viv.Kinna.SignalR/`（`AddKinnaSignalR<THub>()` / `MapKinnaHub<THub>()` / `KinnaHubBase<THub>` / `KinnaClientSender<THub>` / `SignalRKinnaTransport<THub>` / `KinnaSignalRConfigValidator`（HubPath 冲突、EnableDetailedErrors 一致性）；`EnableSignalR=false` 时发送器透传内层、`MapKinnaHub` 变空操作但不映射端点；进程级 `EnableDetailedErrors` 由 `HubOptions` 延迟读配置）、`Viv.Kinna.WebSockets/`（`AddKinnaWebSockets<THub>()` / `MapKinnaWebSocket<THub>()` / 原生端点 `KinnaWebSocketEndpoint<THub>` + `KinnaWebSocketRegistry<THub>` 连接/组表 + `CompositeKinnaClientSender<THub>` 按「连接是否在本进程」分流 + `KinnaWebSocketMetrics`（`kinna.ws.*` 专属指标）；注册顺序须 SignalR 在前、WebSockets 在后；两套传输共用一份协调器与准入，`ForceDisconnect` 之类要走 `TerminateConnectionAsync`）、`Viv.Kinna.Hosting/`（`AddKinnaFromAssembly<TMarker>()` / `KinnaAssemblyOptions`（`IdentityResolver`/`Admission` 开放泛型、`AllowDefaultAdmission`、`ExtraAssemblies`、`ConfigureHub`）/ `KinnaHubAssemblyScanner` / `KinnaAssemblyPortGuard`）。
**`Ack`/`Resync` 共用一份「每用户已确认消息」**：`Ack(long[] messageIds)` 逐条记 Id，记到 `KinnaOptions.DeliveryIdLimit`（默认 200，配 0 只留水位）就清空只留水位（等价全部标记已收到），水位只进不退、身份取自连接表；`Resync(lastMessageId)` 拿水位比客户端持有的决定 `NeedBackfill`（无记录时保守为 true），并把逐个记下的 `DeliveredMessageIds` 回给客户端跳过。
存储走 `IKinnaDeliveryStore<THub>` 端口 + `KinnaDeliveryState`，Kinna 不绑实现，Herta 把水位落库（`EtChatDelivery`，一用户一行，`LastDeliveredMessageId` 只进不退）、明细落 Redis（一个 Hash，字段 `ids` 是逗号分隔的 Id 列表，保留 7 天，超 `DeliveryIdLimit` 清空），Redis 故障时 `Ack` 仍写库、`Resync` 只剩水位没有明细，客户端多补拉一次；水位读取失败才退化成要求补拉。
`IKinnaConnectionPool.Remove` 返回被移除的连接身份（一步摘除，避免与清扫各扣一次在线态），连接表按 `(SubjectId,UserId)` 与 `(AppId,SubjectId,UserId)` 两级索引（按用户查是 O(1)，这是每条消息每副本都走的路径）。
**健康检查** `KinnaConnectionHealthCheck<THub>`（`EnableHealthCheck` 默认开，`AddHealthChecks()` 一个 Hub 一条）：报连接数 / 最久未续租 / 距上次清扫，清扫没跑过或超三个周期、最久未续租超两倍租约都记 `Degraded`，清扫时间由 `KinnaSweepClock<THub>` 记录。
**上行限流** `KinnaUplinkLimiter<THub>`：按连接固定窗口（自管窗口表，连接注销时 `Release`；不用 `PartitionedRateLimiter`——它按 key 建的分区没有淘汰 API，而连接 Id 每次重连都是新的），**分两档各记一套窗口**——`KinnaUplinkChannel.Command`（`UplinkPermitLimit` 默认 20 次 / `UplinkWindowSeconds` 默认 10 秒，管 `Ack`/`Resync`）与 `KinnaUplinkChannel.Heartbeat`（`UplinkHeartbeatPermitLimit` 默认 60 次 / `UplinkHeartbeatWindowSeconds` 默认 10 秒，只管 `Ping`），配 0 关闭对应通道。分开是因为 Ping 单次就是 2-3 次 Redis 往返（`EXIST`+`EXPIRE`）但它是保命操作：共用一个桶时大群刷屏把 Ack 配额吃光会连带挡掉心跳，租约不续→90 秒后清扫→掉线重连→更急。被挡的 Ping 仍回 Pong 但**不续租，且回表里真实的 `lastSeen + ttl` 而不是 `now + ttl`**（回后者等于假装续过，客户端会按它安排下一次心跳，而表里倒计时没停）、被挡的 Ack 回 `KinnaAckStatus.Throttled`、被挡的 Resync 回 `Throttled = true` 且 `NeedBackfill = false`（限流期间给补拉信号等于把压力转给数据库），计 `kinna.uplink.throttled`；**被挡的 Ack/Resync 都带 `RetryAfterMs`** —— 回窗口剩余（上限 60s），串行队列满那条路径回固定 200ms，客户端据量级自己分辨「配额用尽」还是「服务端忙」，也才谈得上退避（只回 `Throttled` 不给时长，客户端猜短了就是收到就重报的忙循环）。
**同一客户端只留一条连接**（`SingleConnectionPerApp` 默认开）：按「租户 + 用户 + AppId」判，新连接登记时先摘旧连接（扣在线态 + 发 `ForceDisconnect`），只在本副本内生效，不同 AppId 的多设备互不影响。
**跨副本踢人**走 `KickUserEverywhereAsync` / `KickClientEverywhereAsync` / `KickSubjectEverywhereAsync` / `KickAppEverywhereAsync`：先踢本机再广播 `KinnaKickCommand`，其余副本由常驻的 `KinnaKickSubscriber<THub>` 收到后只调本地 `KickUserAsync`/`KickClientAsync`/`KickSubjectAsync`/`KickAppAsync`（调 `*Everywhere` 会成环）；四档粒度靠 `SubjectId`/`UserId`/`AppId` 是否为 0 区分（整租户 / 该用户所有客户端 / 只踢某一端 / **某一端的全部用户跨租户**），本地查询分别走 `(SubjectId,UserId)`、`(AppId,SubjectId,UserId)` 两条索引，按 app 那档走 `GetConnectionIdsByApp` 遍历 `_connectionLookup`（低频管理动作，不给热路径加索引维护）；**`KickAppEverywhereAsync` 是唯一允许 `SubjectId = 0` 的粒度**，订阅端必须同时满足「`AppId > 0` + `UserId = 0` + `SubjectId <= 0`」才认它，缺一个当脏消息丢——判宽了会让一条漏填租户的消息变成「踢掉这个 app 的所有人」；广播端口 `IKinnaKickBus<THub>` 由宿主实现（Kinna 不引 Redis），未注册时整体空转、退化成只踢本机。
**订阅端必须串行**：下发线程（Redis 接收线程）只 `TryWrite` 进有界队列（256，满了丢新的并记 `kinna.kick.remote.dropped`），单读者按序 `await` 处理器 —— 两条指令并发会同时摘同一批连接、软踢帧交错写进待发队列，而直接在下发线程上 `await` 会把全进程共用的接收线程堵住，别的 Hub 的订阅也一起收不到消息。
控制面刻意不走 Nana 业务总线：封号要立刻生效，MQ 积压会把「立即」拖成分钟级。
**支持一个进程托管多个 Hub**：每次 `AddKinna<THub>()` 只给该 Hub 建一套 Session（池/发送器/键/配置/清扫循环），业务注入 `IKinnaSession<自己的Hub>`；具体 Hub 类型只在注册点闭合（`IHubContext<T>` 不能按基类型解析），其余代码走 `IKinnaClientSender`。
配置在 `VivOptions:KinnaOption`（`KinnaOptions.ConfigPath` 常量，Kinna 不引 Engine 所以写死路径），再读 `VivOptions:KinnaOption:<Hub 类型名>` 覆盖，最后 `configure` 回调；节点不存在且没给回调时 `AddKinna` 直接返回、一个服务都不注册（null = 不跑长连接）。
依赖只有 `FrameworkReference Microsoft.AspNetCore.App` + `Viv.Contracts` + `Viv.Log` —— **刻意不引 `Viv.Engine`（身份解析留业务 Hub）、`Viv.Nana`（框架不认识 MQ）、`Viv.Redis`（投递水位通过端口落业务侧）**


---

### Vivian — the application layer (`src/Vivian/`)

**Domain projects (DDD-style per bounded context):**

| Domain | Core | Api | Worker |
|---|---|---|---|
| **Apex** | `Viv.Apex.Core` | `Viv.Apex.Api` | `Viv.Apex.Worker` |
| **DeepRed** | `Viv.DeepRed.Core`（预留骨架，0 个 `.cs`；`Viv.DeepRed.Entity` / `Viv.DeepRed.Tests` 同为空） | `Viv.DeepRed.Api` | `Viv.DeepRed.Worker` |
| **Herta** | `Viv.Herta.Core` | `Viv.Herta.Api` + `Viv.Herta.Link` (SignalR) | — |
| **Mobius** | `Viv.Mobius.Core` | `Viv.Mobius.Api` | `Viv.Mobius.Worker` |
| **Coser** | — | `Viv.Coser.Api` (TickerQ integrated) | — |

> Mobius 的实体在 `Viv.Entity/Database/Mobius/`（`Ot*` 前缀：Agent / Conversation / Message / Tool / ToolCall / ModelProfile / TokenUsageDaily 等 15 个）。README 的目录树早先列了它、这份文档漏了，补齐。DeepRed 反过来：这份文档列了它、README 没标注它其实是空骨架。

**Shared/cross-cutting:**

| Project | Role |
|---|---|
| `Viv.Entity` | EF entity classes organized by domain (e.g. `Database/Apex/`) |
| `Viv.Elysia` | Request validation pipeline — `RequestFilterAttribute`（`RequestParameterValidator` 校验 `IApiRequest` 子类）+ `ApiRequestBase` 请求基类; **操作日志** — `OperationLogFilterAttribute` + `ElysiaLogContextAccessor`（AsyncLocal 预置容器，见下）；业务工具 `Magic/`：二维码、Excel 导入导出 |
| `Viv.EventContracts` | Shared message/event class definitions for inter-service messaging |
| `Viv.Generators` | 应用专用源生成器（netstandard2.0，继承 `Viv.Odette` 基类，字符串全名匹配特性） |
| `Viv.Meta` | 生成代码宿主（net10.0，挂 Viv.Odette + Viv.Generators 两个 Analyzer，业务引它拿生成类型） |
| `Viv.Apex.Proxy` | **业务侧 gRPC 代理层**，一个下游服务一个目录：`Common/`（`IProxyModule` 每个服务一个模块 + `ProxyEndpointOption` / `VivProxyOptions` 集合节点 + `AddVivProxies()` 扫描注册）、`Apex/{Ports,Proxies}`（`IProxyApexAppService` 业务端口 + `ApexAppServiceProxy` 实现，实现是 internal）、`Contracts/`（只有 `.proto`，按域分子目录）。**命名约定 `IProxy{服务}{能力}Service`**，`IProxy` 前缀标明跨网络调用。配置统一在 `VivProxies` 集合节点下（`VivProxies:Apex:ServiceName`），加服务只加一个 `IProxyModule` 实现，注册入口与配置结构都不动。框架级能力（`AddVivGrpcServer`/`AddVivGrpcClient`/服务端租户拦截器/`AddVivGrpcKestrel`）在 `Viv.Keke`。**gRPC 四种调用形态目前没有自动化夹具**（原 `Viv.ServiceProxy.Tests` 已随代理层重构删除，其中的 proto 与桩一并移除）。⚠️ 这类示例不能放回本项目的 `Examples/`：自动发现是全局的，任何引用本项目的宿主都会映射出那个假数据服务（Apex.Api 当时就被带上了） |
| `Viv.Toolbox` | **业务侧通用工具箱（控制台）**：`VivAppBuilder` 的第一个真实宿主，跑 `VivCliHost` 的 REPL。走 Apex 域的配置（`DIOptions` 扫 `Viv.Apex.Core`、`EntityTypeOptions` 指 `Viv.Entity.Database.Apex`、库是 `viv_apex_master`），但 `NanaOption` / `OutboxOption` 都为 null —— 工具既不消费 MQ 也不该跟 Worker 抢发件箱；`InboxOption.RetentionDays: 0`，启动路径不碰库 —— 改表结构要靠它自己的 `initviv` 命令（`Cmd_InitViv`），不由启动触发（见 `### Schema sync`）。`Program.cs` 里 `VivCliHost` 先于 `AddVivApp` 构造、`StartAsync` 之后才 `UseContainer`，先后顺序是有意的（见 `### Startup: one-liner API & Worker & Gateway`）|

**REST + gRPC 明文端口约束**：gRPC 需要 HTTP/2。
明文下 `Http1AndHttp2` 只认 TLS/ALPN，不认 h2c prior-knowledge 前缀（Grpc.Net.Client 明文即发前缀）→ 回 `HTTP_1_1_REQUIRED`；严格 `Http2` 会把 HTTP/1.1 REST 打挂（400）。
故 REST 与 gRPC 必须**分开端口**。
**配置驱动（宿主零手工接线）**：appsettings.json 的 `VivOptions.KekeOption.GrpcOption`（`Protocol` + `Port`，`Protocol` 是唯一开关，`None`/缺省 = 不占端口）启用时，`AddVivApi` 自动调 `AddVivGrpcKestrel(port)`（`Viv.Keke.Grpc`：gRPC 端口绑严格 HTTP/2，并把 urls——`--urls`/`ASPNETCORE_URLS`/launchSettings——显式 `Listen` 回 HTTP/1.1；显式 `Listen` 会顶掉 urls 生成的端点，必须重绑，无 urls 回落 Kestrel 默认 5000；声明端口即自动调 `AddVivGrpcServer` 含租户上下文恢复拦截器）+ `VivGrpcDiscovery` 自动发现注册 gRPC 服务，`RunVivApi` 在 `MapControllers()` 后自动 `MapGrpcService<T>`。MagicOnion 走同一条判据：`Protocol` 含 MagicOnion 时，DI 半段由 `KekeRegister` 调 `AddVivMagicOnionServer`，端点映射半段由 `RunVivApi` 自动 `MapVivMagicOnionServices` —— 宿主同样零手工接线（映射必须有 `IEndpointRouteBuilder`，所以只能劈在 `Build()` 之后）。
**自动发现约定**：grpc_csharp_plugin 生成的基类（如 `TenantGrpcServiceBase`）**不继承 `ServiceBase`**，以基类上的 `[BindServiceMethod]` 特性沿基类链判定（`VivGrpcDiscovery.FindServices` 先 `TypeScanMagic.ForceLoadReferencedAssemblies()` 强制加载懒加载程序集）。
**Apex.Api 已配 7001，托管真实的 `ApexAppQueryService`；Herta.Api 配 7002 但自身没有 gRPC 服务，已不引 Apex.Proxy**。
示例那套四形态夹具原在 `Viv.ServiceProxy.Tests`（已随重构删除），宿主不再被自动挂一个假数据服务；非 gRPC 宿主服务 `KekeOption.GrpcOption: null`（死属性 `EnableGrpc` 已移除）。

### IM 模块（Herta + Kinna）的几条硬约定

- **断连走 `IKinnaClientSender.TerminateConnectionAsync`，不是发一帧 `ForceDisconnect` 就算完**：SignalR 没有服务端硬断的 API，只能软踢；原生 WebSocket 的 socket 在服务端手里，`KinnaWebSocketRegistry.Terminate` 先入队软踢帧、等写循环排空再 `Abort`。
  只发帧不硬断的话，客户端不配合（进程冻结、忽略未知帧）会一直停在「连接表里已经没有它、推送永远到不了、它自己还以为连着」的黑洞态 —— 线上最难定位的一类「连接正常但收不到消息」。
  同一类兜底：`PingAsync` 对表里没有的连接回 `KinnaPong.Alive = false` 且 `LeaseExpiresAt = now`（不再谎报租约），原生端点收到后先把 Pong 发出去再关 socket，SignalR 侧 `ChatHub.Ping` 补一发 `ForceDisconnect` 再 `Context.Abort()`。
  **原生连接上的所有写都必须经过 `KinnaWebSocketConnection` 的写队列，包括关闭帧**（`CloseOutputAsync`）：读循环直接对 socket 调 `CloseOutput` 会和写循环并发，关闭帧一旦抢到前面，客户端就只看到断线、看不到「为什么关」。
  **等关闭帧写出必须带上限**（`WebSocketCloseTimeout`）：写循环可能先死（请求中止会先取消它），队列里的关闭指令就再没人消费，无上限的 `await` 会把请求连 socket 一起挂到进程结束。
  **软踢和停机只入队不等**（`EnqueueClose`）：那边自己有宽限兜底，再 `await` 一遍必然超时（宽限比 `WebSocketCloseTimeout` 短），指标上会多一条假的 `close_timeout`。
  **关闭流程一开始，在途回帧只丢弃、不许硬断**（`KinnaWebSocketConnection.MarkClosing`）：收到对端 Close / 判定失效 / 帧过大时，先标记 closing，再排空串行队列，最后排关闭帧。
  关闭帧一入队写循环就封队列，这些回帧注定发不出去；不标记的话它们会走 `Unbind→Abort`，把还没被客户端读走的关闭握手掐成 1006（协议上收到 Close 后本来也不许再发数据帧）。
  **关闭只做一次**：`TryEnqueueClose` 用 `_closeQueued` 挡住第二条关闭指令，端点的 finally 还要先判 `registry.IsClosing` —— 对端不读时关闭帧会等满 `CloseFrame` 才失败、失败后 socket 状态仍是 `Open`，只看状态就会再关一遍，单连接 10 秒才收尾、`close_timeout` 还翻倍。
  **写循环退出前必须结算在途的关闭指令**（`_closeCompletion.TrySetResult(false)`）：取消或发送异常会从送数据帧那一步直接跳到 catch，留在队列里的关闭指令再没人处理，调用方白等满超时并记一条假的 `close_timeout` —— 那不是超时，是写循环死了。
  **`IsClosing` 要看 socket 状态**（`CloseReceived` / `CloseSent`）：对端先发 Close 到 `MarkClosing` 之间有窗口，其间来的推送入队必然失败，只看 `_closing` 会被当成慢客户端走 `Unbind→Abort`，把还没被读走的关闭帧掐成 1006。
  **在线态（`IKinnaPresenceSink`）抛异常只降级**：`OnlineAsync` / `RenewAsync` / `OfflineAsync` 都走 `PresenceSafelyAsync`，失败记 `kinna.presence.failed{op}` 后继续 —— 它是展示信息，不该有「能不能连上」「心跳回不回 Pong」「旧连接踢不踢得掉」的裁决权。
  **握手帧必须赶在加组之前**：`RegisterAsync` 的 `onRegistered` 回调在 `SubscribeAsync` 之前发 `Connected` —— 加组一完成群推送就能到达这条连接，晚发的握手帧会排在业务帧后面。
  **停机不能直接 `Abort`**：`AbortAll` 先给每条连接补一个 1012（Service Restart）再摘表硬断 —— 1006 会被客户端当成网络故障立刻重连，滚动发布时整个机群一起撞上来；慢客户端连 1012 都塞不进队列时直接硬断、不参与等待（`shutdown_unsent`），否则每次停机都要白等满宽限。
  原生端点处理上行是 catch-all 的：一条指令失败只记日志、不回帧，不拆连接 —— 动作已经在 101 之后，抛出去 Kestrel 只能 abort，客户端连原因都拿不到。
  **读循环不许 `await` 指令**（`ReadLoopAsync` 只做读 + 解码 + 分流）：`ping` 走旁路（有在途上限），`ack` / `resync` 进有界队列由单读者按序消费。
  以前是 `await HandleMessageAsync(...)`，一条 Ack 卡在存储上，后面的帧连读都读不出来，客户端收不到 Pong 就重连 —— 重连风暴把存储压得更死，这类「越忙越断」只能靠拆队解，不能靠调大超时。
  **队列满了同样不许等**：`TryWrite` 失败就把这一帧丢掉并立刻回 `Throttled`（`Ack` 回 `KinnaAckStatus.Throttled`，`Resync` 回 `KinnaResyncResult.Throttled` 且 `NeedBackfill = false`），读循环继续读。
  这里做背压等于把心跳一起堵死 —— 客户端判定掉线重连，重连风暴反过来压垮存储，正是拆队想解决的那个循环；丢回执不丢消息（水位不推进，客户端会重报），代价只是客户端稍晚确认。
  失效关闭只由读循环发（旁路和无序派发只置 `expiredSignal` 信号叫醒它、并用 `expired.Cancel()` 打断在途指令，两者都不碰 socket 的读）：取消 `ReceiveAsync` 会把 WebSocket 打成 `Aborted`，关闭帧随后写不出去，客户端只拿到 1006。
  关闭帧写出后还要在 `CloseHandshakeGrace`（默认 200ms）内等一帧对端 Close 完成握手，否则 finally 的 `Unbind→Abort` 发 RST 会把对端没读走的关闭帧冲掉。
  两边都关会发两次关闭帧。
- **连接建立路径上的旁路查询失败不许阻断连接**：`IKinnaGroupSource` 查群失败只记 Warning + `kinna.groups.failed`，本次不加组，连接照常建立 —— 群服务不是 IM 的可用性前置条件。端口带 `CancellationToken`，连接已中止就别继续查。
- **上行应答要带状态，不能只回一个数**：`Ack` 返回 `KinnaAckResult`（`Accepted` / `Throttled` / `UnknownConnection` / `Failed`），不许退回裸水位 `long`。以前四种情况都回 `0`，客户端分不清「记下了但没新水位」和「根本没记下」——前者不用重报，后者必须重报，混在一起只能一律重报或一律不管。落库失败降级成 `Failed` 而不是抛异常：抛出去在 SignalR 里只是一次调用异常，客户端看不到「该重报」这个信号。`Resync` 同理共用同一份上行配额，被挡时回 `Throttled = true` 且 `NeedBackfill = false` —— 限流期间给补拉信号，等于把压力从长连接搬到数据库。读投递水位失败同样降级而不是抛：退化成 `NeedBackfill = true`（增量拉取幂等，多拉一次比漏消息便宜），计 `kinna.resync.failed`。
- **群推送只给「租户 + 业务群 Id」，组名由投递流程生成**：`KinnaPushTarget.ToGroup(subjectId, groupId)`，不接受现成的组名字符串。组名带租户前缀（`IKinnaKeys.GroupName`），业务自己拼一旦漏了租户，跨租户串组不会报错，只会把消息发给不该看的人；前缀只有 `IKinnaKeys` 知道，拼错了同样静默。同理 `IKinnaPushTarget` 的字段别再加回 `GroupName`。
- **时间只能从 `TimeProvider` 取，不许直接读墙钟**：`KinnaConnectionPool` / `KinnaConnectionCoordinator` / `KinnaConnectionLeaseSweeper` / `KinnaConnectionHealthCheck` / `OutboxWorker` / `OutboxStore` / `OutboxDispatcher` / `InboxStore` / `InboxDispatcher` / `VivAsyncTaskWorker` / `VivAsyncTaskContext` / `VivAsyncTaskService` 的构造函数都带 `TimeProvider? timeProvider = null`（不传回落 `TimeProvider.System`，老的 `new KinnaConnectionPool()` / `new InboxStore(repo, logger)` 不用改）。
  **已迁移的模块**：`Viv.Kinna`、`Viv.Skirk.Outbox`、`Viv.Skirk.Inbox`、`Viv.Skirk.AsyncTask`，都挂了 `BannedApiAnalyzers` + `BannedSymbols.txt`，本项目内出现 `DateTimeOffset.UtcNow` 直接编译报错（`RS0030`）；`.editorconfig` 只在各自目录生效 —— 其他模块还有一百多处没迁（其中一半是日志时间戳、展示字段，本来就不该改），规则提到根目录只会把构建刷满然后被人关掉。
  新增一个模块时按同样的三件套走：csproj 加分析器、目录内放 `BannedSymbols.txt` + `.editorconfig`、构造函数加可选 `TimeProvider`。
  测试用 `FakeTimeProvider.Advance` 推时间，不再有 `Backdate` 那种往时间戳上打洞的后门（`Backdate` 已删）。
  定时等待用 `Task.Delay(delay, timeProvider, ct)`，否则清扫 / 轮询 / 清理循环只能真等一个 interval 才测得动（两个 `Dispatcher`、`LeaseSweeper`、Skirk 的主轮询与心跳都已改成这种写法）。
  **`PeriodicTimer` 不认 `TimeProvider`**，凡是带定时间隔的循环一律用 `Task.Delay`，别为了「写法更顺」退回 `PeriodicTimer`。
  **`CancellationTokenSource.CancelAfter` 没有 `TimeProvider` 重载**，任务超时要写成 `new CancellationTokenSource(delay, timeProvider)` 再 `CreateLinkedTokenSource` 联动。
  **测量耗时仍然用 `Stopwatch` / `GetTimestamp()`**，不要拿两个 `UtcNow` 相减：NTP 一回拨就出负数，限流窗口和超时判定会直接失效。
  取 `DateTime` 列值时用 `GetUtcNow().UtcDateTime`（Kind=Utc），Npgsql 拒绝写 Kind=Unspecified 到 `TIMESTAMPTZ`。
- **事件契约的属性必须 public setter**：发件箱与 MQ 都用 `System.Text.Json` 默认选项（`OutboxJson.Options` 是 `JsonSerializerDefaults.Web`），**非 public setter 反序列化时不会赋值**。`SendMessageEvent.Message` 踩过：序列化正常、消费端拿到空串，实时推送只剩空正文；单测直接构造事件、不经过序列化，所以测不出来。契约新增字段别写 `private set`，动过的补一条 JSON 往返断言（`SendMessageEventTests`）。
- **群消息读写都校验成员**：`SendMessageAsync` 与 `PullMessagesAsync` 都是先 `_groupMembers.IsMemberAsync(tenantId, targetId, userId)` 再往下走。少了读这一侧，知道 GroupId 就能拉全群历史。
- **代发不做服务端权限判定**：`SendMessageAsync` 里 `FromUserId` 给了就按被署名人发 —— 这是对外提供的「模拟发送」能力，谁能代发由调用方（或网关）自己判定。Herta 不认识调用方的角色体系，也不该在这里猜；`IVivContext` 上没有、也不该加 `IsAdmin` 之类的字段。Herta 只守两条：租户永远取登录身份（请求体不带 `TenantId`），群聊发送校验「被署名人」在群里。评审报告里 S3 的「代发权限未修」按设计如此读，不是缺陷。
- **建群要发 `MembershipChangedEvent`**：`CreateGroupAsync` 与 `AddGroupMembersAsync` 一样入队 `Joined`，`UserIds` 要带上群主（多端场景下他的其他设备也要进组）。不发的话，已在线的新成员要等重连才收得到群消息。
- **会话行并发靠两样**：`ChatSessionRepository.GetOrCreateAsync` 先用分布式锁（键 `chat:session:{租户}:{用户}:{类型}:{对端}`）夹住「查不到 → 插入」，拿到锁后**再查一次**；取不到锁退化为直接插入（宁可极小概率多一行，也不能发不出消息）。这只是应用层兜底，**唯一性要手工建索引**（`SchemaSynchronizer` 不生成索引）：

  ```sql
  CREATE UNIQUE INDEX UX_ChatSession_Direct ON EtChatSession (TenantId, UserId, ChatSessionType, TargetUserId) WHERE TargetUserId IS NOT NULL;
  CREATE UNIQUE INDEX UX_ChatSession_Group ON EtChatSession (TenantId, UserId, ChatSessionType, GroupChatId) WHERE GroupChatId IS NOT NULL;
  ```

  索引建好后并发首条消息会抛唯一约束异常，`InsertAsync` 已捕获：记 Warning 后按定位列重查，查到就复用那一行，查不到（如 PostgreSQL 上冲突已终止整个事务）把原异常抛出 —— 宁可报错，也不静默留下重复行。
- **一条消息的写路径不要退回逐行**：`FindDirectPairAsync` 一次查双方会话 → `AppendAsync` → `TouchManyAsync` 一条 UPDATE 改两行 → 发件箱入队，常见路径 4 次往返。逐会话 `GetOrCreate` + 逐行 `TouchAsync`（每行先按主键查再更新）是 8 次。
- **投递水位落库，明细留 Redis**：`EtChatDelivery` 一个用户一行（`TenantId` + `UserId`），`LastDeliveredMessageId` 只进不退，`Ack` 走 `IChatDeliveryRepository.MergeAsync`（行不存在时插入，并发首条撞唯一约束就回查改更新），明细（最近确认过的 Id 列表）仍放 Redis Hash。重连判断补拉以库里的水位为准，Redis 挂了只是少一份明细、多补拉几条。索引要手工建：

  ```sql
  CREATE UNIQUE INDEX UX_ChatDelivery_User ON EtChatDelivery (TenantId, UserId);
  ```

  表由 `initviv` 的 `SchemaSynchronizer` 建（`SyncTableAsync` 不在启动路径上），或者手工 DDL。注意 `Ack` 现在每次是「库一次读改写 + Redis 一次脚本」——客户端批量确认时摊销得掉，如果以后 Ack 频次上去了，再加「水位涨够 N 条或隔 X 秒才落库」的节流。

### Aspire orchestration (`src/Vivian/Viv.Aspire/`)

| Project | Role |
|---|---|
| `Viv.Aspire.AppHost` | .NET Aspire orchestrator — launches all services with dependency ordering |
| `Viv.Aspire.Gateway` | **YARP** reverse proxy — 由框架层 `VivStartGatewayExtensions` 启动；限流、输出缓存、JWT 解析（`TokenOption` 对称密钥，**只解析不强制**）、认证后向透传 `x-viv-*` 上下文头（appId/subjectId(=TenantId)/userId/serviceName/holder-id）；路由从 Aspire 服务发现自动生成，下游服务自行鉴权 |
| `Viv.Aspire.ServiceDefaults` | OpenTelemetry tracing/metrics, `/health` + `/alive` endpoints, service discovery, HTTP resilience；`WithMetrics` 的 `AddMeter("Viv.Xxx")` 与 `WithTracing` 的 `AddSource` 都是**手写死的名单**（见 `### 链路追踪（自建 span）`），为此它有一条指向 `Viv.Contracts` 的 ProjectReference（本项目唯一一条，之前是零） |

### Test (`src/Test/`)

Unit test suites, one per framework project — `Viv.Aoi.Tests`、`Viv.Delusion.Tests`、`Viv.Engine.Tests`、`Viv.Momo.Tests`、`Viv.Nana.Tests`、`Viv.Skirk.Tests`（含原发件箱 / Inbox 用例）、`Viv.Redis.Tests`、`Viv.Sandrone.Tests`。CI（`.github/workflows/dotnet.yml`）会跑全量测试并上报覆盖率。业务层的测试项目（`Viv.Elysia.Tests`、`Viv.Herta.Tests`）在 `src/Vivian/` 各自项目旁。

#### `Viv.Fakes` —— 测试替身集中在此，**不得散落到各测试项目**

`src/Test/Viv.Fakes/`：全仓**唯一**允许手写替身（mock/fake/stub）的地方。各测试项目 `ProjectReference` 它，项目内只留「**被测对象 + 探针 + 测试数据**」。硬性要求：**实现不能分散在各测试项目** —— 想改一处替身行为，只应该有一个文件要改。

- **不是测试项目**：csproj 写死 `<IsTestProject>false</IsTestProject>` 且**刻意不带** `Microsoft.NET.Test.Sdk` / `xunit` / `coverlet.collector`（替身没有一个用到 xUnit 类型）→ `dotnet test Viv.slnx` 静默跳过它，不会报「没有可用测试」。带测试 SDK 反而会被当测试宿主去跑。
- **不参与覆盖率**：程序集级 `ExcludeFromCodeCoverage`（实测 coverlet 遵守，cobertura 里 `Viv.Fakes` 类数 = 0）+ CI 侧 reportgenerator `-assemblyfilters:"-Viv.*.Tests*;-Viv.Fakes*"` 双保险，覆盖率汇总脚本里另有 `SKIP_PREFIXES = ('Viv.Fakes',)`。
- **文件组织按接口族**：`Logging.cs`（`RecordingLogger : ILoggerContract`）、`Context.cs`（`TestContext : IVivContext` + `TestContextAccessor : IVivContextAccessor`）、`Messaging.cs`（`RecordingEventPublisher` / `RecordingLocalEventPublisher` / `RecordingDistributedLock`）、`Caching.cs`（`TestBucket` + `CacheSut : DataAccessCacheBase<TestBucket>` + `CacheDoubles`）、`Audit.cs`（`MomoAuditSut : MomoDatabase`，暴露 `protected` 的审计填充方法）、`Transactions.cs`（`KernelStub : ITransactionKernel`）、`Outbox.cs`（`StubOutboxRepository : IOutboxRepository`）、`Hosting.cs`（`StubHost` / `FakeRequest : IApiRequest` / 泛型 SignalR 替身 `FakeHubContext<THub>`）、`Kinna.cs`（`RecordingKinnaClientSender` / `StubKinnaConnectionPool` / `StubKinnaGroupSource` / `StubKinnaPresenceSink`）、`Grpc.cs`（三个流替身）、`Proxies.cs`（`TestProxy : DispatchProxy` + `NopProxy`）、`XUnitTestMagic.cs`（`CreateOptions<T>`）、`Containers.cs`（`ContainerTests` —— Testcontainers 集成测试的开关判据，环境变量名与跳过文案只此一份；各测试项目的 `[DockerFact]` 只是它的薄壳，因为特性必须继承 xUnit 的 `FactAttribute`，而本项目刻意不带 xunit）。
- **只有两个替身是 `internal`**：`KernelStub` / `StubOutboxRepository` 要桩的接口（`ITransactionKernel` / `IOutboxRepository`）本身是 internal，而 **public 类实现 internal 接口是 CS0061**，故替身只能 internal，靠 `InternalsVisibleTo` 放给 `Viv.Engine.Tests` / `Viv.Skirk.Tests`（`Viv.Fakes.csproj` 里那两条 IVT 就是为它俩开的，**不要为了让替身「哪都能用」而全开**）。生产侧 `Viv.Engine` / `Viv.Skirk.Outbox` 各反向加了一条 `InternalsVisibleTo Include="Viv.Fakes"`。
- **⚠️ `TestProxy` / `NopProxy` 不能加 `sealed`**：`DispatchProxy.Create<T, TProxy>()` 要**派生**动态类型，`TProxy` 必须可跨程序集继承。这两个类是全仓唯一不能用 `sealed` 的替身。
- **`XUnitTestMagic.CreateOptions<T>` 原来住在生产程序集 `Viv.Contracts`，已搬进这里** —— 测试设施不该跟着业务代码发布。
- **留在原地的（判据：被测对象的一部分 / 按程序集名被扫描 / 纯测试数据，搬了会静默变红）**：
  - `EngineTestEnv` + `VivEngineStaticStateCollection`（`Viv.Engine.Tests`）—— 带 `[CollectionDefinition(DisableParallelization = true)]`，是**该项目的并行度策略**。
  - Nana 的 `VivConsumer<T>` / `VivLocalConsumer<T>` 子类 —— `NanaRegisterTests` 写死 `AssemblyName = "Viv.Nana.Tests"` 并断言扫到它们。
  - `TestEntities.cs`（`Viv.Momo.Tests`）—— `TenantFilterTests` 写死 `AssemblyName`/`ClassNameEndsWith` 让 EF 扫，搬走 EF 扫不到实体、两条 `EfOnModelCreating_*` 静默变红。`ExposedEfAppContext` 同因。
  - Engine 的探针服务与 `ConsumerStub` —— 是**扫描算法的输入数据**，搬走会污染扫描范围。
  - `SampleController`（Elysia，带 `[OperationLog]` 的探针控制器）、各测试事件 POCO、`TestPayload`、`GrpcTestServer`（真 in-process Kestrel 夹具）。
  - `Viv.DeepRed.Tests` 目前是空项目（0 个 `.cs`，`dotnet test` 报「没有可用测试」，属既有状态）。`Viv.Apex.Tests` 已不是空项目（3 个文件 / 873 行，见上一版文档的过时说法）。
- **新增测试项目时**：直接 `ProjectReference ..\..\Test\Viv.Fakes\Viv.Fakes.csproj`（`src/Vivian/` 下的项目多退一级为 `..\..\Test\...`），不要在本项目里另起替身。

---

## Key Patterns

### Startup: one-liner API & Worker & Gateway

Do **not** copy `Program.cs` boilerplate. Use the framework extension methods:

```csharp
// ── API ──────────────────────────────────────────
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddVivApi(mvc => mvc.Filters.Add<RequestFilterAttribute>());
builder.RunVivApi(app => app.MapDefaultEndpoints());

// ── Worker ────────────────────────────────────────
var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();
builder.AddVivWorker();
builder.Services.AddHostedService<Worker>();
builder.RunVivWorker();

// ── Gateway（YARP 反向代理）─────────────────────────
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddVivGateway();                      // 读 appsettings.json 的 VivOptions + viv.ratelimit.json；路由从 Aspire 服务发现自动生成
builder.RunVivGateway(app => app.MapDefaultEndpoints());

// ── 控制台 / WinForms / WPF 桌面程序 ────────────────
var app = VivAppBuilder.Create(args);

// 要接 DI 的命令宿主就得在这时候构造：容器是 AddVivApp 那一刻建起来的，
// 之后再往 Services 里登记不会进容器
var vivHost = new VivCliHost(new CliOptions { AppName = "..." }, app.Services);

app.AddVivApp();                              // 自己的注册写在它之前：app.Services.AddSingleton<IFoo, Foo>()
var provider = await app.StartAsync();        // 起宿主 + VivLocator.Initialize，返回根 provider
vivHost.UseContainer(provider);               // 接上宿主容器，命令才解析得出依赖

try { /* 跑 UI 或 REPL */ }
finally { await app.StopAsync(); }
```

- `VivAppBuilder`（`Viv.Engine/VivAppBuilder.cs`）是第四种宿主，给 API / Worker / Gateway 之外的场景用。它是实例门面而不是 starter：`Create(args)` → `AddVivApp()` → `StartAsync()` / `StopAsync()`，暴露 `Services` / `Configuration` / `Options` / `Provider`。`AddVivApp` 干的是 `AddVivApi` 里除 MVC 之外的那几件事（`AddVivConfig` → Autofac 根容器 → `AddViv` → Serilog → 编码注册）；`StartAsync` 是 Build → `VivLocator.Initialize` → `IHost.StartAsync`。仓库里的实例是 `Viv.Toolbox`。
- **两个方向都开**：`Services`（MS DI，Build 之前登记普通服务）与 `ConfigureContainer(Action<ContainerBuilder>)`（Autofac 那一层，模块 / 装饰器 / 泛型注册这些 MS DI 表达不了的）。容器是 `AutofacServiceProviderFactory` 自己 `new` 的，回调那一刻才拿得到，所以 `ConfigureContainer` 登记的东西攒在列表里、到 Build 时才回放。**`StartAsync` 之后容器已经建好了，再登记不会生效 —— 那种情况直接抛**，别让它变成无声失效。
- `Provider` 是 `StartAsync` 之后的宿主容器，给 `new` 出来的窗体和控件用（构造注入够不着它们，只能回头找容器）。**要 Scoped 服务（`IMomoDbContext` / `IVivContext`）得自己 `CreateScope()`** —— 从根 provider 直接解析拿到的会是进程级那一份。
- ⚠️ 桌面宿主必须显式 `ContentRootPath = AppContext.BaseDirectory`（`VivAppBuilder` 构造里已写）：从快捷方式启动时 cwd 是随机的，不指程序目录的话 `appsettings.json` 静默读不到，全部配置回落默认值。反过来说，**测试进程的输出目录里只要有被引用项目带过来的 `appsettings.json`，`VivAppBuilder` 就会加载它** —— 用例要断言配置得先 `Configuration.Sources.Clear()`。
- ⚠️ `VivLocator.Initialize` 的 `_initialized` 是永不重置的静态量，第二次调用直接抛 `请勿重复初始化！`，所以一个进程只允许 `StartAsync` 一次。`VivAppBuilder` 自己也挡了第二次 `StartAsync`。测试因此不起真宿主（与仓库既有的启动期测试同一口径），端到端验证靠真跑 `Viv.Toolbox`。
- `SetVivContext` / `ClearVivContext` 给桌面程序的登录流程用：写的是 **Singleton** 的 `IVivContextAccessor` 上的 `AsyncLocal`，不是 Scoped 的 `IVivContext`（后者从根 provider 解析在 `ValidateScopes` 下直接抛）。值随 ExecutionContext 往下流，哪个线程调就只对那条线程的后续可见 —— 登录成功后要在主线程调一次。没 `StartAsync` 就调会抛 `InvalidOperationException`。
- 控制台工具不想在启动时碰库：`InboxOption.RetentionDays` 配 0（`InboxDispatcher.ExecuteAsync` 开局就先跑一轮清理，配 0 时直接返回），启动路径就不该改表结构。
- `AddVivApi` / `AddVivWorker` handle config load, Autofac setup, `AddViv()`, MVC/filters, CORS, Swagger, and encoding registration.
- `RunVivApi` handles Build → VivLocator → **`UseForwardedHeaders`**（信任网关透传的 `X-Forwarded-Proto/Host/For`，避免 `UseHttpsRedirection` 把浏览器 302 甩出网关直连下游）→ Swagger UI (dev) → middleware pipeline → Run. Accepts an `Action<WebApplication>? configure` for custom endpoints (`UseTickerQ()`, `MapHub()`, etc.).
- `RunVivWorker` handles Build → VivLocator → Run.
- `AddVivGateway` handles config load、Autofac、`AddViv()`、JWT 解析（读 `TokenOption` 对称密钥，**只解析不强制**）、CORS、OutputCache、RateLimiter、`AddReverseProxy().LoadFromMemory(...)`（路由/集群从 Aspire 服务发现自动生成）；`RunVivGateway` 管道：Build → VivLocator → WebSocket → CORS → OutputCache → RateLimiter → Authentication → Authorization → **上下文头透传**（先剥离客户端伪造的 `x-viv-*` 头与 `x-request-token`，再剥离 query 里客户端直传的身份参数 `tenantId/userId/appId`，认证后从 token claims 回填 `x-viv-appid`/`x-viv-subjectid`(=TenantId)/`x-viv-userid`/`x-viv-servicename`/`x-viv-holderid`（网关当前 `LockHolderContext`）并 HMAC 签名写 `x-request-token`）→ `MapReverseProxy` → Run。**路由不带 AuthorizationPolicy** —— 网关不鉴权，下游服务自己用 `[Authorize]` 控制。
- **SignalR/WS 认证**：网关 JwtBearer 支持 `access_token` 查询参数认证（`JwtBearerEvents.OnMessageReceived`，SignalR 升级请求无法带 `Authorization` 头）；客户端经 `/ws/{短名}/...` 需带有效 JWT 才能获得身份（经 `x-viv-*` 头下传），下游 hub（如 `ChatHub`）读 `RequestTokenResolver.GetContextFromHeaders` 取已验身份，**无身份即 `Context.Abort()`**——不再信任客户端 query 直传的 tenantId/userId/appId。
- **`x-request-token` 防重放**：签名载荷含 unix 时间戳（token 格式 `{unixSeconds}:{base64Sig}`），下游验签时校验 ≤300s，超时/旧格式（无冒号）一律拒绝——截获签名头组也不能无限期重放冒充。
- **头部契约/白名单集中存放**：上下文头名（`x-viv-appid`/`x-viv-subjectid`/`x-viv-userid`/`x-viv-servicename`/`x-viv-holderid`/`x-request-token`）**单一来源定义在 `VivHeaderContract`（`Viv.Contracts`，gRPC/HTTP 跨层共用，Keke/Apex.Proxy 拦截器读它）**，`VivRunDefine`（`Viv.Engine.Abstractions`）以别名引用保持既有调用点不变；HTTP 状态码白名单仍在 `VivRunDefine`。网关/`RequestTokenResolver`/`VivApiResult` 跨层共用同一来源。
- **holderId 跨进程传播**：`LockHolderContext` 仍是进程内 AsyncLocal；跨进程走签名头 `x-viv-holderid`（HMAC 载荷第 5 个字段，与身份头同组）。**网关是信任根**：`RequestTrackMiddleware` 在 `ServiceType=Gateway` 时一律 `GenerateHolderId()`，认证后回填并签名。下游 API 验签通过且带头才 `SetHolderId(上游)`，否则本进程生成——客户端无密钥伪造不了。gRPC 客户端 `VivGrpcInterceptor` 注入当前 holderId 并纳入签名，服务端 `VivGrpcServerInterceptor` 验签后 `SetHolderId`。`NanaEnvelope.Context.HolderId` 由发布端从 `LockHolderContext` 盖章，Worker `VivConsumer` 优先用它（不再用 `TraceId` 当 holder）。
- **内部签名密钥 `EnvOption.InternalToken`**：`RequestTokenResolver.GetInternalSecret()` 只取 `VivEngine.VivOptions?.EnvOption?.InternalToken`（appsettings.json 的 `VivOptions.EnvOption` 节点，网关与**所有服务必须配同一个值**，32 位随机 hex），**不回落** `TokenOption.SecretKey`。未配 InternalToken 时不验签，按原行为信任身份头——只用于无租户数据场景；**holderId 除外**（无密钥一律本进程生成，不信任客户端头）。
- **路由自动生成**：`VivGatewayRouteBuilder.Build()` 从 Aspire 注入的 `services__*` 环境变量（`WithReference`）为每个服务生成 3 条路由 + 1 个集群，**零手写 JSON**（无 `viv.yarp.json`）。新增 API 只需在 AppHost 加 `WithReference`：
  - `/{短名}/api/{**catch-all}` → `/api/{**catch-all}`（标准 API，如 `/apex/api/...`，`PathPattern` 匹配替换吃掉短名前缀）
  - `/docs/{短名}/{**catch-all}` → `/{**catch-all}`（Scalar 文档）
  - `/ws/{短名}/{**catch-all}` → `/{**catch-all}`（SignalR / WebSocket 透传）
  - **短名 = 服务名 `split('-')[1]`**（`viv-apex-api` → `apex`）；第二段冲突时（`viv-herta-api` 与 `viv-herta-link` 都是 `herta`），`-api` 保留基础短名，其余服务拼接剩余段（`herta`+`link` → `hertalink`），保证集群 ID 唯一。
- **下游自鉴权**：`AddVivApi` 自动注册 JwtBearer（读 appsettings.json 的 `VivOptions.TokenOption`），控制器用 `[Authorize]` 逐个控制；`TokenOption` 为 `null`（如 hertalink）则跳过注册保持匿名——此时 `RunVivApi` **不调用** `UseAuthentication/UseAuthorization`（否则匿名服务首请求抛 `IAuthenticationSchemeProvider` 无法解析）。网关只解析透传，不拦截未登录请求。
- **网关代理文档**：`/docs/{短名}/{**catch-all}` 路由（如 `/docs/apex/scalar/`）把各服务 **Scalar** 文档经网关透出，欢迎页服务标签即指向此（不跳服务自身地址）。前提：Scalar.AspNetCore ≥2.16 生成的 HTML 用相对路径（`openapi/v1.json`、`./scalar.aspnetcore.js`）且自带子目录 basePath 计算，`PathPattern: "/{**catch-all}"` 去掉 `/docs/{短名}` 即可；链接需带尾斜杠 `/scalar/`，否则下游 302 后浏览器会请求网关根路径 `/scalar/`。路由自动生成，欢迎页零映射。
- **JWT SecretKey ≥ 32 字节**：IdentityModel 8.x 的 HS256 强制要求 ≥256 bit（`IDX10720`），且 `TokenOption` 必须在**所有会签发/验证 token 的服务间保持一致**（含网关）。
- `AddServiceDefaults()` and `MapDefaultEndpoints()` are **caller-side** Aspire concerns; the framework does not reference Aspire.

### Configuration: `VivOptions` node in `appsettings.json`

> **凭据不入库**：入库的 `appsettings.json` 里所有凭据类值都是空串 —— `EnvOption.InternalToken`、`TokenOption.SecretKey`、`S3Option.AccessKey/SecretKey`、`LogOption.SeqApiKey`、`CacheOption.RedisOptions.ConnectionString/Password`、`DatabaseOption.MasterConnectionString`、`NanaOption.RabbitMq.Password/SagaConnectionString`、Coser 的 TickerQ 连接串。三处来源按环境补上：
> 1. **本地开发**：`appsettings.Development.json`（`.gitignore` 已排除，且是**整份覆盖**，所以每个 host 都有一份带真实值的副本）—— 新机器 clone 后没有这个文件，要自己建或向团队要；
> 2. **生产**：环境变量 `VivOptions__TokenOption__SecretKey` / `VivOptions__EnvOption__InternalToken` / `VivOptions__DatabaseOption__MasterConnectionString` 等（层级用双下划线连接，标准配置链已生效）；
> 3. **不要再往 `appsettings.json` 里填**：那份是共享的、会被提交的。
>
> ⚠️ `TokenOption.SecretKey` 为空时 JwtBearer 注册直接抛 `IDX10720`，这是有意的 fail fast —— 生产漏注入会在启动时炸，而不是静默用空密钥签 token。数据库/Redis/MQ 的连接串为空同理，在首次使用时报错。

Every API / Worker / 工具箱 project carries a `VivOptions` node in its `appsettings.json`. It is bound via `configuration.GetSection("VivOptions").Get<VivOptions>()`（MS ConfigurationBinder）by `VivConfigLoader.Load(IConfiguration)`，which also writes the static `VivEngine.VivOptions` snapshot. Sub-sections drive all subsystem wiring:

> **绑定入口全进程只有一个（`VivConfigLoader.Load`）**：绑一次、快照一次、注册一次。以前三个 starter 各自 `LoadVivConfig` + `AddVivConfig` 把同一份 appsettings.json 绑两遍、`VivEngine` 再深拷一份，最终是三份互不相干的对象图 —— 改配置只落在其中一份上。现在 starter 里就一行 `var vivOptions = builder.AddVivConfig();`，它内部调 `Load`（绑定 + 写 `VivEngine.VivOptions`）再 `RegisterOptions`，**返回那份 VivOptions** 供后续 `VivAutofacRegister(vivOptions)` / `AddViv(vivOptions)` / JWT / CORS / gRPC 判据复用。快照就是绑定产物本身，**不再是深拷贝副本**。
>
> **DI 注册（推荐的消费方式）**：`AddVivConfig()`（`VivConfigLoader`，静态实例模式）把每个非 null 子配置**双注册**进 DI —— `AddSingleton(T)` + `AddSingleton(IOptions<T>)`。另有 `AddVivConfigFromConfiguration()` 走 `Configure` + `IOptionsMonitor` 支持热更新，但**只注册 `IOptions<T>`、不注册 `T` 本身**（注入具体类型会解析失败）；它同样调 `Load` 写快照，所以**热更新只对 DI 路径生效，静态快照是启动时冻结的那份** —— 走 `VivEngine.VivOptions` 的静态读取点（`RequestTokenResolver.GetInternalSecret`、网关服务名判定、`ApiStartedMiddleware`）看不到刷新。领域服务/中间件/拦截器一律**构造注入**配置（如 `IOptions<NanaOptions>`、`VivInternalTokenOptions`），不要再走静态通道；静态快照只保留给 Engine 自身的静态路径。`VivEngine.SetVivOptions` 是 `internal`，只有同程序集的 `VivConfigLoader` 调得到。**`VivConfigRegistry` 已无任何调用者**（2026-09-14 全部改为 DI），仅类定义留存。

> **环境变量覆盖（走标准配置链后生效）**：`VivOptions__*` 可覆盖任意节点（如 `VivOptions__EnvOption__InternalToken`、`VivOptions__TokenOption__SecretKey`）——此前绑定绕过 IConfiguration 时 env 对 viv 配置无效。各服务 appsettings.json 目前仍直接携带凭据（迁移现状，非本次引入）；要彻底抽离需配合 env/user-secrets/Key Vault 提供程序覆盖。

| Section | Drives |
|---|---|
| `EnvOption` | Environment (`Env`/`ServiceName`/`MachineId`/`ServiceType`) + `InternalToken`（x-request-token 内部签名共享密钥，网关与所有服务同值） |
| `DIOptions` | Type-scanning rule collection（数组，元素为 `FilterTypeOptions`）for auto-registration of services/repositories |
| `LogOption` | Logging backend（Serilog）：`LogType` / `MinimumLevel`（默认 Information）/ `IsUseConsole`·`IsUseFile`·`IsUseSeq` / `LogFilePath` / `SeqUrl`·`SeqApiKey` |
| `CacheOption` | Redis connection + memory cache toggle |
| `DatabaseOption` | Database type, read-write split, entity scan targets, `SlowQueryThresholdMs`（慢查询阈值，默认 1000，0 = 关，见 `### 慢查询与指标`） |
| `NanaOption` | MQ provider（`Provider`: RabbitMq / Pulsar）+ `RabbitMq`/`Pulsar` 子配置、consumer type list、retry count、Saga DB |
| `OutboxOption` | 发件箱：投递器开关、轮询间隔、批大小、重试上限、租约、建表、保留期。**为 null = 不启用**（见下） |
| `InboxOption` | Inbox 清理：保留期（默认 7 天）、批大小（默认 1000）、清理间隔。**与别的子配置不同 —— 为 null 不是「不启用」**：Inbox 只看 `DatabaseOption`，节点缺席就用默认值照常清理，要关掉把保留期配成 0（见下） |
| `TokenOption` | JWT secret/expiry/issuer |
| `KekeOption` | HTTP client enable + gRPC（`GrpcOption { Protocol, Port }`，`Protocol`: None/Grpc/MagicOnion/Both） |
| `TickOption` | TickerQ scheduler config |
| `KinnaOption` | 长连接（Kinna）：`HubPath` / `Prefix` / 租约 / 清扫 / 限流 / 健康检查 / 单连接。**为 null = 不跑长连接**，`AddKinna<THub>` 读到节点不存在且无回调时直接返回；多 Hub 用 `KinnaOption:<Hub 类型名>` 覆盖 |

### DI: Autofac root + MS DI delegation

`builder.Services.AddViv(vivOptions)` registers all Banshee services into MS DI. The `AutofacServiceProviderFactory` sets Autofac as the root container — all MS DI registrations are delegated to Autofac for resolution.

Business-layer services and repositories are registered via **type scanning** driven by `DIOptions` — an array of scan rules (assembly name, namespace, class name suffix, e.g., `"ClassNameEndsWith": "Service"`); all rules are unioned, and the engine does not distinguish "service" vs "repository" rules.

- **API:** `builder.Host.UseServiceProviderFactory(...)` + `ConfigureContainer(...)`
- **Worker:** `builder.ConfigureContainer(new AutofacServiceProviderFactory(), ...)`

`VivLocator.Initialize()` is called during startup and provides static access for scenarios where constructor injection is unavailable.

### Paradox（内置 IOC 容器）

上面那条路（MS DI 注册 → Autofac 根容器 → `VivLocator` 静态桥）是**框架自己**用的。`Viv.Aoi/Paradox/` 是另一件事 —— 一个自足的轻量容器（`IVivContainer` / `IVivScope` / `VivContainer`），与 Autofac 那条线互不相干，三方库或宿主想自己拿一个容器时用。三生命周期、构造注入 + 工厂注册、循环依赖检测、`IDisposable`/`IAsyncDisposable` 自动释放。

**与 MS DI 的桥接是单向的**：`VivContainer` 实现了 `IServiceProvider` / `IServiceProviderIsService` / `ISupportRequiredService` / `IServiceScope`，可以直接塞进只认这些接口的地方；反过来把宿主的容器当成 `IVivContainer` 用走不通。构造函数收一个可选 fallback（通常就是宿主自己的 `IServiceProvider`），自己没注册的契约转交过去，因此「大部分服务归 Viv、少数几个还留在宿主」的过渡期不必一次搬完。

- **注册面**：三个生命周期各有四种写法 —— 双参泛型 `AddScoped<TContract, TImpl>()`、双参 Type 版 `AddScoped(Type contract, Type impl)`、工厂 `AddScoped<TContract>(Func<IVivContainer, TContract>)`，以及**自注册** `AddScoped<TImpl>()` / `AddScoped(Type impl)`（契约就是实现类自己，省掉把同一个类型写两遍）。自注册的泛型版约束只有 `where TImpl : class`，**没有**双参版那条「必须可赋值给契约」—— 契约本来就等于实现自己，容器不做可赋值性校验。单参泛型与 `AddSingleton<TContract>(TContract instance)` 参数个数不同、单参 Type 版与双参版同理，两组重载并存不撞。
- **重复注册默认抛异常**，注册方法上的 `bool allowOverride = false` 传 `true` 可以让后来的顶掉先前的（双参泛型 / 双参 Type / 实例 / 工厂 四组各带一个，自注册那组不带 —— 契约就是实现自己，覆盖没有语义；要换实现必然换契约，走双参版）。覆盖是**装配期**的动作，边界卡在「契约有没有产生过实例」上：产生了就抛。判据不能只看 `_singletons` 里有没有 —— 实例注册从登记那刻就压在那儿，它本来就现成，顶掉没有构造过程可言，所以要连同旧描述符的 `Instance is null` 一起判。**覆盖实例注册时必须顺手把 `_singletons` 里那份摘掉**，否则解析先撞上它、新描述符根本没机会被看到（只换描述符 = 覆盖了却没生效，编译与测试都不会吭声）；被顶掉的旧实例仍留在释放清单里 —— 登记那刻所有权就转移给容器了，半路摘掉等于让它没人管。作用域内的实例缓存根容器看不见，所以 Scoped 那一档的冻结判不出来，只能靠「覆盖在启用前做」这个约定。
- **唯独没有 `IServiceScopeFactory`**，只能由 `ServiceProviderVivContainer`（`Paradox/` 里的适配器）承担：容器自己的 `CreateScope` 返回更窄的 `IVivScope`，而 **C# 不允许靠返回类型协变去隐式实现接口成员（CS0738）**，两个 `CreateScope` 只能是两个方法。适配器就是为补这一个接口而存在，别把它当多余的一层；它 `Dispose` 会连同被包装的容器一起释放。适配器 `CreateScope()` 直接返回容器原生的 `IVivScope` —— 那本身就是完整的 `IServiceScope`，再套一层是白加对象。
- **🔴 fallback 必须是一层作用域一份，不能都指向 fallback 的根**：`Resolve` 的未命中分支写的是 `scope._fallback`（`CreateScope` 时从 fallback 的 `IServiceScopeFactory` 另开一层），不是 `_root._fallback`。写成根的话，从 fallback 解析出来的 Scoped 全落在它的根上，**每个 Viv 作用域拿到的都是同一个实例，Scoped 静默退化成单例**，编译与测试都不会吭声。`VivContainerMsDiTests` 里两条「两个作用域拿到的 Scoped 不是同一个」专钉这个（容器一条、适配器一条）。
- **🔴 MS DI 的具体 `ServiceProvider` 自己并不实现 `IServiceProviderIsService`** —— 实现它的是内部的 `CallSiteFactory`，只能从 provider 里解析出来（实测 `asProvider is IServiceProviderIsService` 为 **False**，`ISupportRequiredService` 也是同一个形状）。所以建容器时由 `ToIsService` **先按实例问、问不到再 `GetService<IServiceProviderIsService>()` 解析一次**，结果存进 `_fallbackIsService`（作用域构造里也要初始化一份，它那层的 fallback provider 与根上不是同一个）；只写 `is` 判断的话对真 MS DI provider 恒为 false，委派整个静默失效 —— 这条单测抓出来过一次。不再每次调用重新解析：`IsService` 正是被按参数类型反复问的那个。
- **⚠️ 经 fallback 转交的那条路不做 captive 检查，而且修不动**：单例构造中解析一个「Viv 没注册、fallback 有、且那边是 Scoped」的契约时 `descriptor` 是 `null`，而 `descriptor.Lifetime` 就是判据本身 —— MS DI 也没有公开 API 能问出某契约的生命周期（`IServiceProviderIsService` 只答「有没有」），所以「两条判断合并」做不到。实测后果随宿主漂移：fallback 默认档**不抛、静默 captive**，宿主开了 `ValidateScopes` 才抛。**桥接的固有代价**。唯一能堵的写法（单例构造期一律不许走 fallback）太钝 —— 单例依赖 fallback 里的单例完全正常。
- **容器自身的契约不走注册表**，它们集中在 `_selfContractTypes`（静态 `HashSet<Type>`）—— **注册期校验与 `ResolveSelf` 共用这一份**，分成两份写迟早有一边多一条少一条，而那种漂移没有任何编译期提示。`IServiceProvider` / `IServiceProviderIsService` / `ISupportRequiredService` 解析回当前实例，`IVivContainer` 一律给根容器。`IsService` 认这些契约，且**只问不建**（不查释放状态，也不构造任何实例）。
- **🔴 `IServiceScope` / `IVivScope` 只在作用域上给实例，根容器上返回 `null`**：根不是一层作用域。给出来的话拿的人会把它当成随手可释放的一层，**一个 `using` 就把整个容器连里面的单例一起拆了**，而它拿的时候完全看不出这一层就是根。`IsService` 同步收窄（根上问这两个也是 `false`），有单测钉着。
- **🔴 自身契约答不出来就是没有，绝不落到 fallback**：`ResolveSelf` 返回 `null` 有两义 ——「不是自身契约」与「是自身契约、但当前语境不给实例」（根上的 `IServiceScope` / `IVivScope`）。`Resolve` 与 `IsService` 在它之后各补一道 `_selfContractTypes.Contains(...)` 就此打住。不拦的话会转交 fallback，**而 fallback 可以是另一层 Viv 作用域**（`new VivContainer(inner.CreateScope())` 合法），实测根容器会把**别人的**作用域交出来 —— 与上一条是同一种事故，只是绕了一道。修之前只有 `ResolveSelf` 那一处收窄，`IsService` 那条同样会漏。
- **在容器自身的契约上注册直接抛 `ArgumentException`**（不是静默忽略）：解析那一步直接给实例、根本不看描述符表，注册进去永远不会生效，留着就是「注册成功了但解析出的是别的东西」。
- **注册期能在静态上判定的错误一律当场抛，不留到解析**：契约与实现之间没有实现关系、**实现是接口或抽象类**（`Type.IsAbstract` 对接口同样是 true，一条判据把两者都盖住；泛型那条路编译期能拦住，`Type` 那条拦不住，放过去要到解析时才炸在「没有可用的公共构造函数」上，离出错的地方很远）。同一把尺子也写在 `IVivContainer` 的类注释里。
- **`IEnumerable<T>` 不支持跨容器合并** —— 本容器没注册就直接转交 fallback，拿回来的是 fallback 那边的集合（多半是空）。这是有意的，别指望把两边的注册拼起来。
- **两条 `GetService(Type)` 重载标了 `new`**（CS0108）：签名与继承来的 `IServiceProvider.GetService` 逐字相同，重写一遍只为挂那两段说明，实现方一个方法同时满足两者。

**并发与释放（一轮加固的结论，改之前先读）**：

- **🔴 释放状态要在构造锁里重查一次**：`GetService` 入口那次 `ThrowIfDisposed` 在构造锁**外面**，线程可能在排队等锁的过程中被换下去，释放正好在这中间整个跑完 —— 之后构造出来的实例会发布进一份已经清空、再也不会有人来收的缓存，**永远不会被释放**。`ResolveSingleton` / `ResolveScoped` 各自在拿到 `_root._constructionSync` / `scope._constructionSync` 之后重查一次（状态归谁就查谁）。窗口只有几十纳秒，`并发解析与释放不会交出没人释放的实例` 是两百轮的压力测试 —— 去掉那一行它**每轮都失败**。
- **释放清单按引用去重，不是按 `Equals`**：两个契约用同一个实例注册（或同一实例既被注册又被解析出来）时会登记两次，默认比较器会把**取值相等但不同的两个对象**并成一条 —— 那样第二次释放就没了，而实例本身还在。用 `ReferenceEqualityComparer.Instance`。
- **两个释放接口都实现的实例，同步路径也走 `DisposeAsync`**：两条路径因此是同一条规则（有异步清理就用它）。代价是同步路径要阻塞等一下 —— 释放发生在停机，等得起；反过来让同步路径优先 `Dispose` 的话，那种只把 `Dispose` 留成空壳的实现会被静默漏掉一次清理，还看不出是哪一条。`_fallbackScope` 那条与实例那一段同样 `try/catch`（同步路径原先没包，异步路径包了）。
- **构造函数个数打平时按参数类型名定序，不用 `MetadataToken`**：元数据顺序只在同一个编译产物里稳定，重编一次就可能换一个构造函数，而换掉了没有任何提示。
- **解析全程同步是这两处 `[ThreadStatic]`（`_resolutionStack` / `_singletonDepth`）的前提**：工厂委托与构造函数注入都不会 `await`，中途没有把线程让出去的地方。哪天要支持异步工厂，这两个得一起换成 `AsyncLocal`，否则 `await` 回来就落到别人的栈上了。
- **根容器上也能解析 Scoped，那份实例落在根自己的 `_scopedInstances` 里、活得和容器一样久** —— 但那**不是**「所有作用域共用一份」：子作用域各自建自己的，根上这份谁都碰不到。反过来说从根解析 Scoped 不会污染子作用域，只是拿到一个比预期长命的实例。
- **`validateScopes` 开关（构造参数，默认关）**：挡的是**间接**那条路 —— 从根解析的 Transient 依赖了 Scoped、又被单例或静态字段接住，那个 Scoped 就事实变成了单例。判据 `Scoped && _root._validateScopes && !scope._isScope`，排在「单例依赖 Scoped」那条之后（都命中时后者信息更具体，实测两条都命中时抛的确实是前者、且点了单例名）。**只覆盖 Viv 自己注册的描述符**：经 fallback 转交的那条路上 `descriptor` 为 null，生命周期无从得知，拦就是猜，所以照旧透传，拦不拦由 fallback 自己决定（fallback 是 MS DI 且开了 `ValidateScopes` 时由它抛自己的 `Cannot resolve scoped service ... from root provider.`）。名字与 MS DI 的 `ValidateScopes` 形似而**范围不同**，那个是整个 provider 统一校验 —— 别按那个理解。**默认关是对的**：根在我们这儿是一层合法作用域，实测 MS DI 默认档也从根给实例、只有开了 `ValidateScopes` 才拒，默认开等于对自足容器做破坏性变更。
- **`Resolve` 的 Transient 分支不取构造锁，那道释放窗口是有意留的**：入口检查过了之后、实例造出来之前容器可能已被释放。单例与作用域靠构造锁里回查堵住，Transient 没有对应机关 —— 但它不进缓存也不进释放清单，交出去归调用方，没有登记会错乱；要关掉只能让它也进构造锁，而那意味着所有 Transient 构造串行化。中途补一次**无锁**的 `ThrowIfDisposed` 只是把窗口缩小、观感上像关掉了，别那么写。
- **解析侧两条快路径不查 `_disposed`，靠「释放必清缓存」这条不变量**：`CollectDisposables` 清的是「这个容器自己的快路径会读的那份」（单例只有根那份，作用域读自己那份），所以释放后快路径必然落空、进构造锁就被 `ThrowIfDisposed` 挡住；已释放后再解析由 `GetService` 入口挡住，快路径根本走不到。改成条件清空就会漏。

### Messaging (Nana)

基于 **WolverineFx 6.42.0（MIT）**（版本单一来源：根目录 `Directory.Packages.props`）+ 可切换 MQ 传输（`WolverineFx.RabbitMQ` / `WolverineFx.Pulsar`，外加 `WolverineFx.EntityFrameworkCore` / `WolverineFx.RuntimeCompilation`）。对外抽象不变（`IVivEventPublisher` / `VivConsumer<T>` / `NanaEvent` / `SubscribeResult` / `NanaEnvelope<T>`），应用层无需感知传输实现。

> **多传输适配**：`NanaOptions.Provider`（`MqProvider.RabbitMq | Pulsar`，默认 RabbitMq）选传输；`VivWolverineConfigurationExtensions` 只剩编排（扫描 / 本地队列 / 失败策略），具体 MQ 的接线下沉到子模块。**契约层 `Viv.Nana.Abstractions`** 放事件 / 信封 / 发布器接口、消费者特性与拓扑、传输契约（`INanaTransport`、`INanaEnvelopeSender`、`NanaTransportCatalog`、`DefaultEnvelopeSender`）、配置 POCO 与传输无关命名 `NanaNaming`；`Viv.Nana` 与 `Viv.Nana.RabbitMq` / `Viv.Nana.Pulsar` 都只引 `Viv.Nana.Abstractions`，互相不引用、不需要 `InternalsVisibleTo`。各传输的地址名在自己模块（`RabbitMqNaming` / `PulsarNaming`），`RabbitMqOptions.BuildUri` 在 `Viv.Nana.RabbitMq` 的 `RabbitMqOptionsExtensions`。`Viv.Nana/Transport/` 只剩 `NanaHealthChecks`。RabbitMQ 实现在 `Viv.Nana.RabbitMq`，Pulsar 实现在 `Viv.Nana.Pulsar`（命名空间分别就是 `Viv.Nana.RabbitMq` / `Viv.Nana.Pulsar`）。子模块 `ModuleInitializer` 向目录登记；目录在简单名加载失败时按输出路径加载 DLL。Saga 在 `Viv.Nana.Saga`，MQTT 在 `Viv.Nana.Mqtt`。本地事件的契约（`NanaLocalEvent` / `NanaLocalEnvelope` / `IVivLocalEventPublisher`）在 `Viv.Nana.Abstractions/Local/`，运行时（`NanaLocalEventPublisher` / `VivLocalConsumer` / `VivLocalConsumerDependency`）在 `Viv.Nana/Local/`（命名空间 `Viv.Nana.Local`）；配置类在 `Viv.Nana.Abstractions/Options/`（命名空间不变）。
> - **Pulsar 拓扑映射**：事件目的地 `persistent://{tenant}/{namespace}/{EventName}Topic`；每服务订阅（Shared）`{EventName}Subscription.{ServiceName}`，`SubscriptionType(Shared)` + `UnsubscribeOnClose(false)`（保留持久订阅与游标）；PerInstance 每实例独立订阅 `…{InstanceId}`（Shared、从 Latest 起收、关闭即退订，等价 auto-delete 队列）；`PrefetchCount` → `ReceiverQueueSize`，`MaximumParallelMessages` → 端点并行度；`ConsumerCount` 在 Pulsar 无对应概念，配了启动期直接抛。
> - **多租户映射抽象**：`IPulsarTenantRouter`（`Resolve(PulsarRouteContext)` → `PulsarNamespaceRef(tenant, namespace)` + `AllTargets` 启动期可枚举）。输入是业务上下文（`AppId`/`SubjectId`/事件类型），输出是 tenant+namespace 二元组，不预设业务 TenantId ↔ Pulsar Tenant 1:1。默认实现 `DefaultPulsarTenantRouter` 读 `Pulsar.Tenant/Namespace` 兜底 + `Pulsar.Routes` 静态规则（按 `AppId`/`SubjectId`，先匹配先赢，目标去重进 `AllTargets`）；复杂策略配 `Pulsar.TenantRouter` 指向自定义 `IPulsarTenantRouter` 实现（`(NanaOptions)` 或无参构造）。
> - **命名空间启动期校验**：`Pulsar.AdminUrl`（如 `http://localhost:8080`，认证复用 `AuthToken` 的 Bearer 头）配了才启用；`AddVivWolverine` 为 Pulsar 注册 `PulsarNamespaceStartupValidator`（`IHostedService`，注册顺序排在 Wolverine 之前、早于监听器启动），启动时 GET `/admin/v2/namespaces/{tenant}/{namespace}` 逐个检查 `IPulsarTenantRouter.AllTargets`：404 汇总抛 `InvalidOperationException`（列出每个缺失目标及 `pulsar-admin namespaces create ...` 命令）；401/403、非 2xx、管理端不可达分别给出可定位报错；`AdminUrl` 为空则跳过并记一条 Warning（不阻塞）。appsettings 的 Pulsar 块已带 `AdminUrl: http://localhost:8080` 占位。
> - **Pulsar 发布路径**：启动期为每个 `AllTargets × 事件类型` 注册 `ToPulsarTopic(...)` 发送端点（端点默认名 = topic 全路径）；`NanaEventPublisher` 按信封上下文（不是当前上下文，保证发件箱重试路由一致）调路由器解析目标，用 `IMessageBus.EndpointFor(topicPath).SendAsync(envelope, ...)` 指定端点，延迟重投用 `DeliveryOptions.ScheduleDelay`（DeliverAfter）。**不能走无目标的 `PublishAsync`**（会把同一条事件扇出到所有已注册目标）。失败包 `VivConnectionException(VivConnType.Pulsar)`（API 过滤器同映射 `MqError`）。
> - **健康检查**：`RabbitMqHealthCheck` 在 `Viv.Nana.RabbitMq`，`PulsarHealthCheck` 在 `Viv.Nana.Pulsar`（DotPulsar 建 producer 探针），由 `NanaHealthChecks.Create` 经目录分派；Engine 不再直接引 RabbitMQ.Client/DotPulsar。检查名 RabbitMQ 保持 `rabbitmq`，Pulsar 为 `pulsar`。
> - ⚠️ **待真机验证**：Pulsar 原生 RetryLetter/DLQ 组合下全局失败策略是否仍生效（当前未配原生 DLQ，`MoveToErrorQueue` 在无原生 DLQ/消息存储时只记日志后丢消息）。

> ✅ **2026-09-30 在 WolverineFx 6.42.0（官方包）上复核过本节三条结论**：① `ServiceLocationPolicy` 默认**仍是** `NotAllowed`（`new WolverineOptions()` 实测值，与包内 XML 注释同口径）→ 「必配」成立；② 队列那组 fluent **确认是空壳** —— `PreFetchCount` / `QueueType` / `ListenerCount` / `MaximumParallelMessages` 四个调用都不抛异常、属性却纹丝不动（实测默认 `PreFetchCount=100` / `QueueType=classic` / `ListenerCount=1` / `MaxDegreeOfParallelism=12`），而直写 `RabbitMqQueue` 属性四项全部落盘 → 「必须直写」成立；③ 失败形状**只对上一半**，见下。
>
> ✅ **③ 的实测（真宿主 + 本地队列，打一条消息进去）**：默认 `NotAllowed` 下 handler 生成直接失败、消息进 error queue，异常是 `InvalidServiceLocationException: Found service locations while generating code for Message Handler for X, but ServiceLocationPolicy.NotAllowed is in effect (it is the default). Service location(s): Service IFoo: Concrete type Foo is not public, so requires service location` —— ①「前置 `InvalidServiceLocationException` 点出类名」吻合；②**触发条件是「实现类型不是 public」**，那三个 `internal sealed` 正是这个形状；③ `Frame chain is being re-arranged` 在 6.42.0 的简单形状下**没复现**（原文那半句按「6.25.3 的观测」读，可能对应依赖接不上 frame 的更复杂情形）。另外**不写的后果比原文轻**：本配置下是消息进死信，不是「每 30 秒炸一次、永远进不了业务代码」。
>
> ✅ **更细的替代已验证可用（2026-09-30 已落地，见下条）**：`NotAllowed` + `GenerationRules.AlwaysUseServiceLocationFor<IFoo>()`（**T 给服务接口，不是实现类型**）下同一个 handler 正常生成、消息跑通、不再打 codegen 警告；本仓现状 `AllowedButWarn` 是同一 handler 跑通 + 一条 Warning。⚠️ 换成它的代价：清单必须**齐**，漏一个就等于把那个 handler 的消息全打进死信（正是上一条的实测形状），所以要换就得先枚举全部非 public 实现，或配一条真跑消息的回归测试。
>
> ⚠️ 另：**该 enum 一直是三档**（`AllowedButWarn` / `AlwaysAllowed` / `NotAllowed`）—— **`AlwaysAllowed` 不是升级带来的**：升级前的 WolverineFx 6.25.3 依赖的是 JasperFx **2.39.5**（6.41.0 → 2.74.0、6.42.0 → 2.76.1），而 2.39.5 里就有这个成员；本机缓存的 JasperFx 2.0.0 / 2.37.0 / 2.39.5 / 2.74.0 / 2.76.1 逐个反射，枚举值列表完全一致。所以本节原文「只有 `AllowedButWarn` / `NotAllowed` 两档、没有『让且闭嘴』」**在当时就是错的**，属文档错误而非版本漂移。本仓 2026-09-30 起不用全局开关了，改成 `NotAllowed` + 逐类型白名单（见下条）。仓里**没有** `NuGet.config` / `Directory.Build.props`（无自定义源），下文「该 fork」可按**官方包**读 —— 空壳行为本身就是官方的，不是打了补丁的产物。

- **Producer:** `IVivEventPublisher.PublishAsync<T>()` / `PublishDelayAsync<T>(TimeSpan, T)` — messages must extend `NanaEvent`。`NanaEventPublisher` 内部包成 `NanaEnvelope<T>`（含 `IVivContext` 快照 `Context`，并从 `LockHolderContext` 盖章 `HolderId`）；RabbitMQ 下调 `IMessageBus.PublishAsync` / `ScheduleAsync`，Pulsar 下按 `IPulsarTenantRouter` 解析目标 topic 后调 `IMessageBus.EndpointFor(topicPath).SendAsync(...)`（延迟用 `DeliveryOptions.ScheduleDelay`）。传输失败抛 `VivConnectionException(当前传输连接类型)`（API 过滤器 `-503`，客户端只回固定文案「消息队列服务异常」），`false` 只表示入参无效。
- **Consumer:** Extend `VivConsumer<T>`, override `ReceiveMessageAsync()` — return `SubscribeResult` 指示成功或重投。
  基类 `HandleAsync(NanaEnvelope<T>, CancellationToken)`（Wolverine handler 约定，`Discovery.IncludeType` 显式注册）先按 `nana:{ServiceName}:{EventType}:{MessageId}` 取 Redis 锁（`IDistributedLock`，未注册则跳过）：**谁取到锁谁进业务**，fanout 下各服务 Key 不同所以各处理一份。
  锁 holder 优先 `envelope.Context.HolderId`，没有才回落 `MessageId`（**不用 TraceId**，避免客户端 `x-trace-id` 污染锁身份）。
  **锁 Key 由 `VivConsumer<T>.GetConsumeLockKey(envelope)` 给出**（`protected virtual`，默认就是上面那把消息级去重锁）：重写它可把锁换成业务粒度（按订单号锁，让同一订单的不同消息互斥），返回 `null` 则这条消息完全不加锁；它在上下文水合**之后**才调用，所以重写方读得到本条消息的 `_context` 与 `LockHolderContext`。
  别返回空字符串 —— Redis 不接受空 Key，会抛异常进死信。
  锁的过期时间由 `VivConsumer<T>.GetConsumeLockTime(envelope)` 给出（同样 `protected virtual`，默认 5 分钟；非正数挡回默认值并记 Warning —— 真实实现对非正数是不抛不记的取锁失败，放任下去表现成「每条消息都进死信」而看不出原因）。
  它管的是**崩溃兜底**不是业务耗时上限：锁取到就自动续期（`LockAutoRenewal` 在过期时间的一半续一次），业务跑多久锁都不会掉，进程被 kill 才是真场景。
  `DistributedLockAccessor` 把 Redis 连接失败包成 `DistributedLockException`（Inner 为 `VivConnectionException`），基类 catch 记 Warning 后抛给 Wolverine。
  然后将结果映射：`Success` → 确认；`Requeue` → 抛 `VivRequeueException`（走全局重试策略）；失败 → 记日志丢弃。
- **延迟重投（`VivConsumer.RedeliverAsync`）**：业务失败想延迟再试时调用 `RedeliverAsync(envelope, delay)`，把**原信封**经 MQ 延迟投递在 delay 后重投（RabbitMQ 延迟交换机 fanout / Pulsar DeliverAfter，各订阅服务各收一份，同服务消费锁保证只进一次业务）。
  `NanaEnvelope` 加 `ReDeliverCount`/`DelaySecond` 字段随信封透传；`IVivEventPublisher` 新增**信封版** `PublishDelayAsync(TimeSpan, NanaEnvelope<T>, ...)` 直接 `ScheduleAsync` 原信封——内容版重载会新建信封，丢 MessageId/ReDeliverCount/DelaySecond/Context（锁 Key 与计数无法存活）。
  重投前 `ReDeliverCount+1`，超过 `NanaOptions.RetryCount` 上限返回 Failed(IsRequeue:false) 丢弃不回队。
  传输失败抛 `VivConnectionException`，原消息未 ack，由 Wolverine 重试；`false` 只表示入参无效。
  上限取 `VivConsumerDependency._nanaOptions.RetryCount`（经 `IOptions<NanaOptions>` DI 注入，配置由 `VivConfigLoader.AddVivConfig` 注册）；`VivConsumer` 构造注入 **`VivConsumerDependency`**（聚合 `ILoggerContract`/`IVivContext`/`IVivEventPublisher`/`IOptions<NanaOptions>`/`IVivLocalEventBus`，加两个可选的 `IDistributedLock?`/`IVivUnitOfWork?` —— 前者未配 Redis、后者未配 `DatabaseOption` 时容器解析不到，Autofac 对可选参数回落默认值；`IVivLocalEventBus` **必填**因为它总是注册的。
  `: IDependency` 经 `AutoDependencyRegister` 自动注册 **AsSelf + Scoped**，子类构造 `: base(dependency)` 透传即可）。
  锁服务异常（`DistributedLockException`，Redis 故障时 Inner 为 `VivConnectionException`）记 Warning 后抛给 Wolverine 重试/死信。
- **配置（`AddVivWolverine`，`AddViv()` 内调用）：**
  - 传输选择与接线都在 `Viv.Nana/Transport/` 的适配器内（RabbitMQ / Pulsar 见本节顶部「多传输适配」）。RabbitMQ 侧仍是 `UseRabbitMq(amqp://user:pass@host:port/vhost).AutoProvision()` — 队列/交换机自动声明（**先清理旧 MassTransit 拓扑遗留的队列**，否则 `406 PRECONDITION_FAILED`）。
  - **RabbitMQ 发布订阅拓扑**：发布侧 `PublishMessage<NanaEnvelope<T>>().ToRabbitExchange({EventName}Exchange)`（fanout 交换机）；消费侧 `ListenToRabbitQueue({EventName}Queue.{ServiceName})` + `transport.BindExchange({EventName}Exchange, ExchangeType.Fanout).ToQueue(queue)`——每个订阅服务建一条**独立队列**绑到交换机，**各收一份**（`RabbitMqNaming.GetExchangeName`/`GetConsumerQueueName` 约定；`ServiceName` = 入口程序集名，同服务多实例共享队列轮询）。**同服务只执行一次由 `VivConsumer.HandleAsync` 取 Redis 锁保证**（Key = `nana:{ServiceName}:{EventType}:{MessageId}`，拿到进业务、拿不到丢弃）；框架仍只负责广播，锁按服务隔离所以 Apex 与 DeepRed 会各处理一份。
  - **消费并发/预取调优**：`VivConsumer<T>` 子类可标 `[NanaConsumer(ConsumerCount, PrefetchCount, MaximumParallelMessages)]` 控制该队列的消费通道数（>1 丢失同队列严格顺序）、每通道预取（basic.qos）、端点最大并行；特性缺席回落框架默认 **prefetch=20**（收敛 Wolverine 原生 100，降低崩溃重投放大）、队列 **Quorum**（多副本防丢消息）。RabbitMQ 适配器内**直接写 `RabbitMqQueue` 属性**（`RabbitMqTransportAdapter`）——该 fork 的 fluent `PreFetchCount/ListenerCount/QueueType` 是空壳（编译通过但不落盘），必须直写。⚠️ 已存在的 classic 队列不会自动变 quorum，重声明类型不一致会 `406 PRECONDITION_FAILED`，切换前需清掉旧队列。
  - **服务定位白名单（2026-09-30 从全局 `AllowedButWarn` 改过来）**：现在是 `opts.ServiceLocationPolicy = ServiceLocationPolicy.NotAllowed`（显式写出，值等于默认）+ 逐类型 `opts.CodeGeneration.AlwaysUseServiceLocationFor(...)`，即官方推荐的收紧写法。
    为什么仍要开洞：`VivConsumerDependency` / `VivLocalConsumerDependency` 注入的 `IVivLocalEventBus` / `IVivUnitOfWork` / `IVivInbox`，实现是 `internal sealed`（`LocalEventBus` / `UnitOfWorkManager` / `InboxStore`），生成的 handler 代码编译在另一个程序集里、`new` 不出来，只能从作用域容器取。
    名单分两处给：默认三条在 `DefaultServiceLocationTypes`；`IVivOutbox`（实现 `OutboxStore` 同样 internal）由 `VivRegister` 经 `extraServiceLocationTypes` 传入 —— **`Viv.Skirk.Outbox → Viv.Nana` 是单向引用，那一行 `Viv.Nana` 永远写不出来**，所以这个入参必须留着（业务层将来若有同类实现，也从宿主/所在层传进来）。
    ⚠️ **名单必须齐**：漏一个，该 handler 的消息全部进死信，异常文本会点名缺哪个类型（`Service IFoo: Concrete type Foo is not public, so requires service location`），照着补一行即可 —— 失败响亮且可自纠，正是它优于全局开关的地方。
    该 enum 一直是三档（`AllowedButWarn` / `AlwaysAllowed` / `NotAllowed`，`AlwaysAllowed` 早在 JasperFx 2.39.5 就有），本仓三档都不用。
    ⏸ **未验证**：另一条能彻底去掉 policy 的路（把那些实现改 public，让 codegen 内联）只验到「10 个文件、能编译」——**实例身份/作用域语义没验**：内联是生成代码自己 `new`，服务定位是从（子）作用域取，两者是否同一实例决定本地事件会不会静默不分发。
  - 全局失败策略：`OnException<Exception>().RetryWithCooldown(指数退避 5s 起、最大 60s，共 RetryCount 次).Then.MoveToErrorQueue()`（死信 → `wolverine-dead-letter-queue`）。
  - **EF Saga 持久化**：`NanaOption.SagaConnectionString` 已配且扫到 `VivSagaState` 子类（`TypeScanMagic.ScanTypes<VivSagaState>()`，需 `ForceLoadReferencedAssemblies()` 强制加载业务 Core 程序集）时启用：`opts.UseEntityFrameworkCoreTransactions(TransactionMiddlewareMode.Lightweight)`（**内联在 options 里**，规避 JasperFx/wolverine#1140 DI 修改 bug；**Lightweight = 无 durable outbox**，默认 Eager 要求数据库消息持久化会抛 "not using Database backed message persistence"）+ `VivSagaDbContext` 映射 `Saga_{SagaTypeName}` 表。
  - **Saga 实体主键**：`VivSagaDbContext.OnModelCreating` 用 `[SagaIdentity]` 标记的属性（如 `OrderSaga.OrderId`）显式 `HasKey`——EF 无法从 Saga 类型推断主键（`Id`/`Version` 都不是约定名），不配置会抛 "requires a primary key"，Wolverine 进而判定无 EF 持久化提供者（"No known Saga persistence provider"）。saga 表（`Saga_OrderSaga`）需预先建好（`EnsureCreated`/迁移）。
  - `TypeLoadMode.Dynamic`（开发默认）需引用 `WolverineFx.RuntimeCompilation`。

#### 本地队列（第三种事件通道）

四族事件的总览（另两族见本节的跨进程那条线、`### Outbox（发件箱）` 与 `### Local events (IVivLocalEventBus)`）。本地队列补的就是「**不阻塞调用方 + 不出网 + 自带重试/延迟**」这个中间档（其余三族都给不了）：

| 基类 | 投递 | 发布接口 | 消费端写法 | 语义 |
|---|---|---|---|---|
| `NanaEvent` | 跨进程 MQ（RabbitMQ / Pulsar） | `IVivEventPublisher` | `VivConsumer<T>` | 跨进程、fanout、每服务各收一份、**当场发** |
| `NanaEvent` | 跨进程 MQ（RabbitMQ / Pulsar） | **`IVivOutbox`** | `VivConsumer<T>` | 跨进程、fanout、**与业务写同事务**（可靠版，见 `### Outbox（发件箱）`） |
| `NanaLocalEvent` | Wolverine 本地队列 | `IVivLocalEventPublisher` | `VivLocalConsumer<T>` | 进程内、**点对点**、异步、**独立 DI 作用域** |
| `LocalEvent` | 本地总线 | `IVivLocalEventBus` | `LocalEventHandler<T>` | 进程内、fanout、同步、**同 DI 作用域** |

**没有第五个基类** —— Outbox 复用 `NanaEvent`，只是换了投递时机（入队 ≠ 发送）。

**与跨进程那条线完全解耦（自带一整套类型，一个现有文件都不碰）**：`IVivLocalEventPublisher` 是独立接口（不是往 `IVivEventPublisher` 加方法 —— 那会破坏它的全部实现者）；`NanaLocalEventPublisher` / `VivLocalConsumer<T>` / `VivLocalConsumerDependency` 同理。本地这条线不引用 `IVivEventPublisher` / `VivConsumer` / `IDistributedLock`。要「一个事件触发多个反应」用 `LocalEvent` + 本地总线（fanout），本地队列是**一事件一消费者**。

- **⚠️ `NanaLocalEvent` 是 `NanaEvent` 的平行根，绝不是子类**：`VivWolverineConfigurationExtensions` 对**每个 `NanaEvent` 子类**都注册跨进程 MQ 发布路由，一旦继承，所有本地事件被绑死成跨进程语义、`PublishAsync` **双发**（MQ + 本地队列），编译期毫无提示。名字带 Nana 极易顺手写 `: NanaEvent`，故有防回归测试钉死（`NanaLocalEventTests.NanaLocalEvent是空标记基类_且与NanaEvent互不继承`）。同理 `NanaEnvelope<T>` 约束写死 `where T : NanaEvent`，改不得，本地队列用自己的 `NanaLocalEnvelope<T>`。
- **拓扑与注册**：`AddVivWolverine` 内扫 `ScanTypes<NanaLocalEvent>()` 逐条 `opts.LocalQueue({EventName}LocalQueue)` + `PublishMessage(NanaLocalEnvelope<T>).ToLocalQueue(queue)`（`NanaRegister.GetLocalQueueName`，与 `RabbitMqNaming.GetQueueName`/`GetExchangeName` 共用 `NanaNaming.GetEventBaseName`）。**按全部子类扫描而非按消费者反推** —— 与跨进程那段对称，保证「发布必有路由」，否则无消费者的本地事件会落进 Wolverine 约定路由。**消费端循环零改动**：`Discovery.IncludeType` 在 `ExtractMessageType` 之前调用，`VivLocalConsumer<T>` 子类返回 `null` 走 `continue`，Wolverine 已能发现其 `HandleAsync`（与现有消费者同一目录即可）。`AddViv()` 里 `AddScoped<IVivLocalEventPublisher, NanaLocalEventPublisher>()`。**`NanaOptions` 不加任何新配置项** —— 没有本地事件时循环空转，零成本。
- **孤儿告警**：无消费者的本地事件没有 RabbitMQ「无绑定队列即丢弃」那种兜底，就是真堆内存。注册期拿不到 logger（`VivLocator` 未初始化），故扫描结论存 `NanaRegister` 静态（`LocalEventTypeCount` / `OrphanLocalEvents` / `RecordLocalQueueScan`），由 `NanaLocalEventPublisher` 首次构造时打一次启动日志 + 逐个 Warning（照 `LocalEventBus`「未分发」Warning 的先例）。
- **`HandleAsync` 与 `VivConsumer` 的差异只有两处**：**无 Redis 消费锁段**（进程内点对点、无 fanout，不存在多实例抢锁），故也**无 `catch (DistributedLockException)`**。其余一致：从信封水合 `IVivContext`、盖 `LockHolderContext`（信封 `HolderId` 优先，无则回落 `MessageId`，**不用 TraceId**）、`Success` 确认 / `Requeue` 抛 `VivRequeueException` / 失败记日志丢弃、`finally` 清理上下文。
- **信封必须带 `Context`**：handler 跑在**后台线程 + 独立 DI 作用域**，`AsyncLocal` 租户上下文不会跟过去；而 `EFAppContext` 全局过滤器在「无上下文」时**不过滤** = 跨租户读。靠 `NanaLocalEnvelope<T>.Context`（发布时快照 + 盖 holder）把租户带过去水合。
- **延迟消息重启即丢**：`PublishDelayAsync` 走 `InMemoryScheduledJobProcessor`（`NullMessageStore` 路径，**不抛异常**），进程重启后未到期消息消失 —— 与 `IVivEventPublisher.PublishDelayAsync` 当前行为**完全一致**，非本次引入。要持久化需另开 `PersistMessagesWithSqlServer` + 迁移。**不要当「延迟队列」用**。
- **失败重试**：全局策略（`OnException<Exception>().RetryWithCooldown(...).Then.MoveToErrorQueue()`）对本地队列同样生效。发布器**不包 `VivConnectionException`** —— 本地队列纯内存、无网络传输，包成 RabbitMQ 连接异常是撒谎，异常原样冒泡。
- **不做（v1 范围外）**：`VivLocalConsumer.RedeliverAsync` 延迟重投（瞬时失败由全局退避重试兜底）；延迟消息跨重启持久化。

### Local events (IVivLocalEventBus)

进程内**解耦的同步调用**，是四族事件里最"没架子"的一族（其余三族见 `### Messaging (Nana)` 与 `### Outbox（发件箱）`）。这条线**自己不 import 任何 `Viv.Nana` 命名空间**。反向的依赖是有的：`VivConsumer` / `VivLocalConsumer` 的 `HandleAsync` 注入 `IVivLocalEventBus` 当作消息消费侧的分发触发点（见 `### Messaging (Nana)` 的「触发点 ③」）——「Nana 的消费者基类认识一个 `Viv.Contracts` 里的接口」，层级方向正常；但四族事件本身仍互不继承、互不引用。

- **用途对比**：跨进程走 `IVivEventPublisher`（出网、消费端是另一个进程/另一个 DI 作用域）；本地事件不出网，**handler 与发布方同一 DI 作用域** —— 注入的 `IMomoDbContext` / `IVivContext` 就是发布方那一个。入队可以发生在工作单元之内；**Flush 发生在成功提交之后**，handler 失败**不能**回滚已经落库的写。需要与写库原子的跨进程消息请用发件箱。`IVivLocalEventPublisher`（Nana 本地队列）同样**不加入**调用方的数据库事务。
- **分发时机**：`PublishAsync` **只入队**，真正分发推迟到**这次请求 / 这次消息消费**正常结束时（触发点见下）。保证 handler 看到「最终定格」的数据状态；失败 → 整队丢弃，一条事件都不发（不留幽灵事件）。
- **事件类型约束（硬约束）**：事件**必须继承 `LocalEvent`** —— `Viv.Contracts` 里的空标记抽象基类，纯限制：本地事件的 handler 写下来就必须执行，所以事件类型不允许随手写（`PublishAsync(new object())` 编译不过）。**各走各的**：要跨进程继承 `NanaEvent` 走 `IVivEventPublisher`（要原子就换成 `IVivOutbox`，事件类型不变），进程内异步点对点继承 `NanaLocalEvent` 走 `IVivLocalEventPublisher`，进程内同步 fanout 继承 `LocalEvent` 走 `IVivLocalEventBus`。⚠️ **绝不可让 `LocalEvent` 去继承 `NanaEvent`** —— `VivWolverineConfigurationExtensions` 对每个 `NanaEvent` 子类都注册了 `ToRabbitExchange` 路由，继承即把所有本地事件绑死成跨进程语义（有防回归测试守着这两点：空标记 + 与 NanaEvent 无继承关系）。
- **写法（两种，都无需特性 / 无需 IDependency）**：继承 `LocalEventHandler<TEvent>`（与 `VivConsumer<T>` 同手感；C# 单继承，一个类只能订阅一个事件）**或**直接实现 `IVivLocalEventHandler<TEvent>`（可订阅多个事件）。扫描目标统一是接口，注册逻辑只有一份。
- **注册**：`AddViv()` → `VivRegister.Register` → `LocalEventRegistration.Register` —— `ForceLoadReferencedAssemblies()` + `ScanTypes(typeof(IVivLocalEventHandler<>))`（`TypeScanMagic.IsMatchType` 已支持开放泛型匹配），遍历处理器的**全部**闭合接口注册（订阅多事件时不漏），再按事件类型注册闭合分发器 `LocalEventHandlerInvoker<T>`，最后 `AddScoped<IVivLocalEventBus, LocalEventBus>()` + `AddScoped<IVivLocalEventScope, LocalEventScope>()`。**泛型处理器定义会被跳过**（闭合 TEvent 未知，继续注册会抛）。这里**扫到 0 个处理器是合法的**（与业务 Service 注册不同），只记日志不报错。
- **`LocalEventBus` 是 Scoped**（与 `IMomoDbContext` / `IVivContext` 同作用域，这是整个设计的支点）。三态状态机 `Pending` → `Draining` → `Done`：`Draining` 态**允许入队**（处理器内递归发布合法，进下一轮）；`FlushAsync` 最多 5 轮，超限记 Error「疑似递归发布」；`Discard`/`Flush` 均幂等。处理器抛异常**直接上抛**（本地事件是主业务流的一部分，不静默吞）。
- **分发器为什么绕一层**：Autofac 作根容器时注入的 `IServiceProvider` 很可能解析到**根作用域**，会把 Scoped 处理器连其 Scoped 依赖解析到根上 —— 正好摧毁「同作用域」这一支点。改为**启动期注册闭合泛型、运行期构造注入** `IEnumerable<IVivLocalEventHandler<TEvent>>`，由 Autofac 从当前作用域解析；flush 时零反射、零容器查询。
- **handler 必须跑完**：HTTP / 消费者 / `IVivLocalEventScope` 触发点一律传 `CancellationToken.None`，**刻意不用 `HttpContext.RequestAborted`** —— 客户端中途断开不该造成「主业务已提交、通知没发出去」的脱节。真能容忍不执行的逻辑就不该用本地事件，该走 MQ。
- **触发点**：① HTTP 主路径 `LocalEventFlushFilterAttribute`（`AddVivApi` 的 `AddMvc` 全局过滤器，排在 `VivExceptionFilterAttribute` **之后**）—— 用 action filter 而不是中间件，因为位置在结果执行/响应写出**之前**，且**看得见业务成败**：异常过滤器置 `ExceptionHandled=true` 后 MVC 会剥离 `ActionExecutedContext.Exception`，唯一的失败信号只剩 `context.Result` 里那个错误 `VivApiResult`（判定用 **2xx 区间**，`Accepted=201` 也算成功）。`next()` 抛异常时过滤器 catch 后 Discard 再上抛，避免「异常过滤器把 HTTP 写成 200、中间件按状态码 Flush」。Flush 失败（主写入若已提交）会把信封改成错误并记 Error「主业务已提交，本地事件分发失败」。② 兜底 `LocalEventFlushMiddleware`（覆盖非 MVC 端点 gRPC / SignalR / health），**必须挂在 `VivContextMiddleware` 之内**（分发要跑在它 `finally Clear()` 租户上下文之前，否则处理器拿不到 `IVivContext`、租户过滤失效）。除 HTTP ≥400 外，还读 `HttpContext.Items[VivRunDefine.ApiResultItemKey]` 里写出的信封，避免「HTTP 200 + 信封非 2xx」误 Flush。响应已开始则无法改写信封，只记日志并丢弃剩余事件。
- **触发点 ③ 消息消费**：`VivConsumer<T>` / `VivLocalConsumer<T>` 的 `HandleAsync` 在 `finally` 里分发 —— 消费成功才 `FlushAsync(CancellationToken.None)`，其余路径（抢锁失败 / `Requeue` / 失败丢弃 / 抛异常）一律 `Discard()`。
  **依赖是「Nana 的消费者基类认识一个 `Viv.Contracts` 里的接口」**，层级方向正常、不产生新项目引用（`Viv.Nana` 本来就引用 `Viv.Contracts`）—— 与当初把 `VivUnitOfWorkAttribute` 放进 Contracts 是同一个先例。
  「不耦合 Nana」那条约束针对的是**四族事件互相继承**，不是这个。
  两个细节：① **必须在 `_context?.Clear()` 之前**（同 HTTP 侧中间件必须挂在 `VivContextMiddleware` 之内那个坑）；② **失败走 `Discard` 而非 `Flush`** —— `Discard` 不抛异常，而 `FlushAsync` 会，`finally` 里抛出的异常会**顶掉在途的 `VivRequeueException`**，把重投语义换成不相干的异常。
  依赖经 `VivConsumerDependency._localEventBus` / `VivLocalConsumerDependency._localEventBus` 注入，**必填不给默认值**（它总是注册的，可空只会制造「忘了传就静默不分发」的坑）。
  构造点全在测试里（`Viv.Nana.Tests` 的 6 个 helper + `Viv.Herta.Tests` 一处），生产侧一律 DI 注入，业务消费者只管 `: base(dependency)` 透传，零改动。
- **触发点 ④ TickerQ 定时任务**：继承 `VivTickerJobBase`（`Viv.Clockwork`），任务体走它保护的 `RunAsync` 即可 —— 内部经 `VivTickerJob.ExecuteAsync` 调 `IVivLocalEventScope.RunAsync`（成功 Flush、失败 Discard 后上抛），并在开工前**硬校验租户快照**（`EnsureSnapshot`：没 `SetSnapshot` 或 `AppId <= 0` 直接抛，不让全 0 快照静默跑 —— 那会让 EF 租户过滤失效、跨租户读）。Coser 的 `BaseJob` 就是这么写的，两个 `[TickerFunction]` 入口都经过 `RunAsync`。**手写 `BackgroundService` 没有统一入口可挂**（`Apex.Worker/Worker.cs`、`DeepRed.Worker/Worker.cs` 是 `dotnet new worker` 模板残留，一秒打一行日志、不碰库），真要发本地事件得自己包 `IVivLocalEventScope.RunAsync` 并放在清理 `IVivContext` 之前；不包的话作用域结束只记一条「未分发」Warning，事件不会被分发。
- **与 UoW 的衔接（⚠️ 单向，别想反）**：目前 `MomoDatabaseContext` 每次写当场提交，「主业务失败 → 事件不发」**现在就有**（失败则整队丢弃）。反过来**做不到**：分发触发点（action filter / middleware / 消费者 `HandleAsync` 的 `finally`）在**服务方法的提交边界之外**，等 handler 跑到时事务早就提交了 —— 此时 handler 失败**无法回滚已提交的写**。所以 handler 里只能做「失败就记日志 / 走补偿」的动作，别指望它还原子；真需要原子就得让 handler 自己开窄事务，或者把这段逻辑收回主业务流。⚠️ **上一版这里写着「届时只需把 flush 触发点上移到事务提交后」—— 那句是错的**，提交后 flush 拿不回已经落库的写。

### Unit of Work（事务）

**两种模式，业务自行取舍** —— 框架不替业务选：

| 模式 | 入口 | 边界 | 适合 |
|---|---|---|---|
| **窄事务** | `IVivTransaction`，`await using` 自动释放 | 业务自己划线，写多少包多少 | 只包住几行写；或事务里要夹非数据库动作（发消息、算东西） |
| **完整事务** | 特性 `[VivUnitOfWork]` + Castle 代理（有接口走接口代理，无接口走类代理） | **整个方法**：进方法开、出方法提交 | 一个应用服务方法就是一次业务操作，不想在业务代码里看见事务 |

```csharp
// 窄事务
await using var tx = await _unitOfWork.BeginAsync();
await _orderRepo.InsertAsync(order);
await _itemRepo.InsertBatchAsync(items);
await tx.CommitAsync();          // 不写这行 → 离开作用域自动回滚

// 完整事务（标在实现类的 public 方法上，无接口的类必须 public virtual，见下）
[VivUnitOfWork]
public virtual async Task<VivApiResult> CreateOrderAsync(...) { ... }
```

契约（`VivUnitOfWorkAttribute` / `IVivTransaction` / `IVivUnitOfWork`）在 **`Viv.Contracts`** —— Worker 侧要读同一个特性，放这儿两边都不用新建引用。实现全在 **`Viv.Engine/UnitOfWork/`**（拦截器要判 `VivApiResult` 信封，而 `VivApiResult` 就在 `Viv.Engine.Abstractions`）——**唯一例外是 `FailDetector.cs`，它住在 `Viv.Engine.Abstractions/` 根**（见下）。

- **⚠️ 特性一律标在实现类上，绝不标接口** —— 接口上标了**完全不生效**：类型级根本标不上去（`AttributeTargets.Class` 不覆盖 interface，实测 `CS0592`），方法级能编译但没人读（注册期扫的是**实现类型**，运行期读 `MethodInvocationTarget`；而接口成员的特性不会被实现方法继承，`inherit: true` 只沿基类链走）。表现是「能编译、能跑、就是不原子」。**本版刻意不支持接口标注**：要支持得在注册期额外扫接口方法、运行期回读 `invocation.Method`，本版不做，避免把「凡实现该接口的类都被开事务」这个副作用藏进契约里。
- **嵌套语义（没有保存点，不是 `TransactionScope`）**：只有**最外层**那次 `BeginAsync` 真正开事务，嵌套返回**子句柄**、不穿透到数据库。子句柄 `CommitAsync()` 是**空操作**（等最外层）；子句柄**未提交就释放 / 显式 `RollbackAsync` / 抛异常** → 整个作用域打上 **rollback-only（粘性）**，此后最外层再调 `CommitAsync` 会先回滚再抛 `VivUnitOfWorkException`（不只记 Warning）—— 拦截器必须看见失败，本地事件才能 Discard 而不是 Flush。**没有保存点** —— 内层回滚不会「只撤销内层的写」，它会拖垮整个事务；要部分回滚就自己用窄事务划线。`CommitAsync`/`RollbackAsync` 均幂等。**被拦方法上的 `CancellationToken` 只传给 `BeginAsync`；`Commit`/`Rollback` 一律 `CancellationToken.None`** —— MVC action 那个令牌是 `HttpContext.RequestAborted`，客户端断线就会取消：提交被取消的后果是「业务成功返回、写却全丢」（`MomoDatabase.CommitTransactionAsync` 对 `OperationCanceledException` 是原样上抛 + `finally` 里 Dispose），回滚被取消则留下没关掉的事务。与本地事件分发那几处传 None 同一取舍。消费者侧 `ConsumerUnitOfWork` 同理。
- **异步拦截必须用第三方包**：`Castle.Core.AsyncInterceptor` 的 `AsyncInterceptorBase`。裸 `IInterceptor.Proceed()` **在第一个 `await` 处就返回**，提交会早于业务方法真正结束 —— 事务边界直接错位。`AsyncInterceptorBase` 实现的是 `IAsyncInterceptor`（**不是** `IInterceptor`），所以 `InterceptedBy` 只认 `IInterceptor`，中间必须垫一层 `AsyncDeterminationInterceptor` 适配器（`Autofac.Extras.DynamicProxy` + `Castle.DynamicProxy`）。有测试钉死这点：提交那一刻的回调里断言业务方法体**已经跑完**。
- **注册期硬校验（把静默失效变成启动失败）**：代理失效时**完全无声** —— 没代理上就没有事务，业务照跑、数据照写、只是不原子，往往到线上数据对不上才发现。所以凡是能静态判定的原因一律 `throw`，启动就挂：非 `public` / `static` / 泛型方法 / 同步方法 / 返回 `ValueTask` / **无接口类型的 sealed / 非 public / 非 public 构造 / 方法非 virtual** / 类型**不是 DIOptions 扫描注册的**（漏进扫描、或标了 `[VivDependency(AsSelf = true)]`）/ 标了特性却没配 `DatabaseOption` / **开放泛型类型上标了特性**（`RegisterGeneric` 不挂代理）。类级与方法级同一把尺子。
  - **有业务接口 → 接口代理，不要求 `virtual`**：`CreateInterfaceProxyWithTarget` 按接口调用、反射转给目标实例，非 virtual（含隐式实现接口的 `virtual final`）同样能拦到。别按 `IsVirtual` / `IsFinal` 加校验 —— 有测试钉着（`UnitOfWorkRegistrationTests.非virtual方法带特性_可以拦截`）。
  - **没有业务接口 → 类代理**：`VivEngineExtensions.RegisterScannedTypes` 按 `ProxyPolicy`（`Viv.Engine/ProxyPolicy.cs`）分流，`AsSelf` + `EnableClassInterceptors`。被拦方法必须 `public virtual`（非 virtual / sealed override 都拦不到），类型必须 public、非 sealed、有 public 构造 —— 任一不满足启动失败。只实现 `IDisposable` / `IAsyncDisposable` / `IDependency` 不算「有业务接口」。`AsSelf` 注册只对 DIOptions 扫描到的类型生效；`[VivDependency(AsSelf = true)]` 那条路没有挂拦截器的位置，仍会在启动期报错。
  - 类级特性与方法级同一把尺子：同步方法一律启动失败；开放泛型类型上标了特性同样启动失败（`RegisterGeneric` 不挂代理）。想让个别方法豁免，标 `[VivUnitOfWork(Enabled = false)]`。
  - **只有带特性的类型才挂代理**，不开全局拦截 —— 没标的零代理开销、零调试干扰。拦截器与适配器都注册成 `InstancePerLifetimeScope`（已实测 Autofac 的代理从**当前**作用域解析拦截器，不会落到根作用域 —— 落根作用域会让并发请求共用同一个事务状态机）。
  - **自调用语义两条路径不同**：接口代理下 `this.OtherMethod()` 走真实实例、不过代理，标了也不生效（要分析 IL 调用点，本版不做）；类代理下虚派发会重新进拦截器 —— UoW 表现为嵌套子事务（提交 no-op，安全），分布式锁表现为同一把 Key 二次取锁，默认不可重入会抛，所以锁方法互相调用必须 `Reentrant = true` 或只标最外层。**接口代理下特性标在最外层公开方法上。**
- **成败判定与本地事件同源（同一份实现，不是两份抄得像）**：`FailDetector.IsFailed` 判 `VivApiResult` 的 **2xx 区间**（`Accepted=201` 也算成功）。`LocalEventFlushFilterAttribute.IsFailed` 对信封那一段**直接调它**——以前是抄了一份表达式、靠一个反射测试盯着两份不漂移，现在只有一份，没有可漂移的东西。**`FailDetector` 因此住在 `Viv.Engine.Abstractions/` 根、与它判定的对象 `VivApiResult` 并排**，而不是塞进 `UnitOfWork/`（塞进去就变成「事务的实现细节被过滤器依赖」）。判据共三条：`VivApiResult` 看 2xx；**`IBooleanResult`（`Viv.Delusion`，`FuncResult` 已实现）取反 `IsSuccess`** —— 业务方法直接返回 `FuncResult` 时成败也认；其余返回值（含未拆包的 `Task<T>`，不能 `.Result` 阻塞）一律视为成功。异常一律回滚后**原样上抛**，不吞。
- **与本地事件的顺序天然正确，不需要钩子**：拦截器在**服务方法**边界提交，flush 触发点是 **MVC action filter**，位置在外层 ⇒ 必然 `提交 → action 返回 → flush`。绝不能反（先 flush 再提交 = handler 看见脏数据 + 回滚后留下幽灵事件）。
- **Momo 事务内核已修（原先是坏的，且从没人用过）**：`MomoDatabase.BeginTransaction` / `BeginTransactionAsync` 原先写 `(IDbTransaction)context.Database.BeginTransaction()`，而 EF 的 `IDbContextTransaction`（`SqlServerTransaction`）**不是** `IDbTransaction` —— 强转必抛 `InvalidCastException`，**而那时真事务已经开在连接上了**，句柄没存住就成了提不了也滚不掉的**悬挂事务**（`IsInTransaction` 为 false、回滚被 `_transaction == null` 挡成 no-op）。同形状的强转在 `ExecuteSqlList` / `ExecuteSqlListAsync` 里还有 **4 处**（自建事务那条路径；外层已有事务时被 `??` 短路所以一直没暴露）。现统一走 **`MomoDatabase.GetDbTransaction(IDbContextTransaction)`**（`IInfrastructure<DbTransaction>.Instance`）——⚠️ **EF Core 10 没有现成的 `GetDbTransaction()` 扩展方法，别去找**（试过，编译不过，这个 helper 就是为此而写）。字段类型仍是 `IDbTransaction?`（Dapper 要它），判空 / `?.Dispose()` / `= null` 逻辑一字未改。实测：开/提/滚、`IsInTransaction` 全部名副其实，悬挂事务消失。
- **⚠️ 事务内的 Dapper 读会直接抛异常 —— 框架不管，业务自己规避**：12 处原生 SQL 逃生口（`FindScalar` / `FindList<T>(sql)` / `Page` 等，`MomoDatabaseContext.cs:1055,1098,1125,1146,1179,1212,1278,1295,1311,1334,1363,1367`）把 `null` 硬编码成 Dapper 的事务参数，实测抛 `VivConnectionException`：*「如果分配给命令的连接位于本地挂起事务中，ExecuteReader 要求命令拥有事务。命令的 Transaction 属性尚未初始化。」*—— **是硬失败，不是脏读**（当前所有服务 `IsReadWriteSplit: false`，`GetAppContext` 把读强转成 Write，读写**共用同一条连接**；将来真开读写分离才会退化成脏读）。走 EF 的 `Find<T>` / `Exist` / `Count` / 谓词版 `FindList` **不受影响**。**框架立场：事务只针对主库写，读不开事务 —— 业务先把数据备好，再开事务。这是业务的活，不是框架的活。**（`ExecuteSqlList` 那条路是例外，它自己把 `_transaction` 传给 Dapper，实测事务内可正常用。）
- **Worker / 消费者**：`VivConsumer<T>` / `VivLocalConsumer<T>.HandleAsync` 按类级或 `ReceiveMessageAsync` 上的 `[VivUnitOfWork]` 显式开合事务（不走接口代理，消费者子类在注册期豁免代理校验）。成功提交后才 Flush；失败 / 重投 / 抛异常回滚并 Discard。标了特性却拿不到 `IVivUnitOfWork`（没配 `DatabaseOption`）时构造即失败，不会静默裸奔。
- **不做（范围外）**：DataFilter / 权限。（**审计接口已另立一节**，见 `### Entity audit` —— 它由 Momo 数据层做，与事务无关。）

### Outbox（发件箱）

**解决的是「写库 + 发消息」不原子**：`await _repo.InsertAsync(order); await _publisher.PublishAsync(new OrderCreatedEvent{...});` —— 先写后发则发失败就永久丢消息、先发后写则消息出去了业务回滚，下游拿着不存在的订单干活。**四族事件通道里只有这一族管原子性**，其余三族都只管投递（`NanaEventPublisher.PublishAsync` 是「当场发出去」，与数据库事务没有任何关系）。

**Outbox 是跨进程那族的可靠版本**：事件类型不变（必须继承 `NanaEvent`，复用现成的 `{EventName}Exchange` fanout 拓扑与消费端 `VivConsumer<T>`），**只是换了投递时机** —— 入队 ≠ 发送。原子性是这个模式唯一的产出。

```csharp
// 窄事务 + 发件箱：订单与待发消息一起成立
await using var tx = await _unitOfWork.BeginAsync();
await _orderRepo.InsertAsync(order);
await _outbox.EnqueueAsync(new OrderCreatedEvent { OrderId = order.Id });
await tx.CommitAsync();

// 或完整事务（[VivUnitOfWork] 挂在外层公开方法上）
[VivUnitOfWork]
public virtual async Task<VivApiResult> CreateOrderAsync(...) { ...; await _outbox.EnqueueAsync(...); }
```

- **⚠️ `src/Banshee/Viv.Momo/**` 一行未动 —— 读写分离是 Momo 最大的价值。** 本模块**完全不碰 EF**：表由手写 SQL 经 `IMomoDbContext` 现成的 Dapper 逃生口读写，`VivOutboxMessage` 是**普通 POCO，不实现 `IEntity` / 不实现 `ITenant`**、不注册 `EntityTypeOptions`。理由三条：① EF 一接管，表名/列名就由命名约定生成（`outbox_message` vs `VivOutboxMessage`），而手写 SQL 用的是不带引号的 PascalCase，两套命名对不上是运行期才炸；② `ITenant` 会带来全局查询过滤器，而投递器跑在后台作用域里，「无上下文/无租户」时过滤规则会静默把行读成空；③ 绕开命名机制本身 —— **DDL 与所有 SQL 全部不带引号**，SqlServer 不区分、PG 统一折叠成小写，两端天然一致。有防回归测试钉死（`OutboxContractTests.VivOutboxMessage既不实现IEntity也不实现ITenant`）。
- **原子性的唯一机关是 `ExecuteSqlAsync`**：它用**写库**上下文（`GetAppContext(DbReadWriteType.Write)`）并把 `_transaction` 转发给 Dapper（`MomoDatabaseContext.cs:688`），所以入队自动并入调用方当前的事务。**换成任何走读连接的执行方式都会让它静默失效**（有持久性、没有原子性，测试全绿、只是不原子）。`OutboxStore` 因此必须 **Scoped** —— 与业务拿到的 `IMomoDbContext` 同作用域才共享同一个 `_transaction` 字段；改成 Singleton / Transient 就等于把入队挪到事务外面去（`OutboxRegisterTests.入队器与仓储都是Scoped` 钉死）。
- **认领（`ClaimBatch`）是唯一的例外，它不走 `ExecuteSqlAsync` 也不走 `FindListAsync`**：所有返回行的原生 SQL 方法（`FindListAsync<T>(sql)` 等）走的都是**读库**上下文，开启读写分离后会打到从库上。改为 `_db.GetDbConnection(DbReadWriteType.Write)` + 自己跑 Dapper（`transaction: null` —— 认领是单条自原子语句，不需要事务参数）。这条路**恰好也绕开了「事务内 Dapper 读必抛」那个坑**：投递器自带 `IServiceScope`，作用域里没有环境事务。
- **多实例安全靠原子认领，不靠 Redis 锁**：SqlServer `UPDATE VivOutboxMessage WITH (READPAST) ... OUTPUT inserted.*`，PG `UPDATE ... WHERE Id IN (SELECT ... LIMIT @BatchSize FOR UPDATE SKIP LOCKED) ... RETURNING *`。**必须是单条 `UPDATE`** —— 先 `SELECT` 再 `UPDATE` 会留一个窗口，同一条消息被两个实例各投一遍（而且编译通过、测试也通过）。这比 `VivConsumer` 那把 Redis 消费锁更强的地方在于：不需要 Redis、不区分谁持锁。
- **表 `VivOutboxMessage`**（业务主库，前缀 `Viv` 让它在业务库里一眼可辨是框架表；`Sql/OutboxMessage.sql` + `Sql/OutboxMessage.pg.sql` 作嵌入资源 —— **文件名与表名不绑定**，同一份文件也提交进仓库供 DBA / 迁移脚本用）：`Id`（`IdMagic.NextId()`，**不用 IDENTITY**，手写 INSERT 不依赖回填）、`MessageId`、`EventType`、`Payload`、`Status`、`RetryCount`、`NextRetryAt`、`LeaseUntil`、`OccurredAt`、`SentAt`、`LastError`、`TraceId`、`RequestTraceId`。`Status`：`0=Pending`、`1=Processing`（已认领、有租约）、`2=Sent`、`3=Failed`（耗尽重试，等人工介入）—— **数值即库里的值**，改一次就等于把所有历史行解读错（有测试钉死）。所有时间列一律 `DateTime.UtcNow` 派生（Kind=Utc）：PG 侧是 `TIMESTAMPTZ`，Npgsql 拒绝写入 Kind=Unspecified。
- **溯源两列（`TraceId` / `RequestTraceId`）只在入队那一刻取得**：投递器跑在后台作用域里，`Activity.Current` 是 `null`、请求上下文也早没了，**不存就是永久丢**。`TraceId` 来自 `Activity.Current?.TraceId`（OTel，dashboard 上给你的那个）；`RequestTraceId` 来自 **`IVivContext.TraceId`** —— 不是 `IHttpContextAccessor`：`Viv.Skirk.Outbox` 是纯 `Microsoft.NET.Sdk` 看不到 ASP.NET Core，而 `VivContextMiddleware` 填的就是 `context.TraceIdentifier`，两者本就同源。**两个都存**是因为前者在 dashboard、后者在响应体与日志里，谁都能拿来反查同一行。无请求上下文时 `IVivContext.TraceId` 给的是**空串**，存成 `NULL` 而不是空串 —— 前者是「本来就没有」，后者在库里长得像「有但是空的」。两列也进了 `ClaimBatch` 的 `RETURNING`/`OUTPUT` 清单，认回来的行与库里的行一致。
- **⚠️ 给这张表加列必须补幂等 `ALTER`**：建表那段是 `IF OBJECT_ID(...) IS NULL` / `CREATE TABLE IF NOT EXISTS`，**对已存在的表整段不进**——只往 `CREATE TABLE` 里加列的话，已建过表的库永远是 `Invalid column name 'TraceId'`，而且是**首次入队才炸**。故两个 `.sql` 后面各跟一句幂等补列（SQL Server 走 `IF COL_LENGTH(...) IS NULL`，PG 走 `ADD COLUMN IF NOT EXISTS`）。`OutboxSqlTests.Columns` 是建表脚本与认领 SQL 两条一致性断言共同遍历的清单，**加列时不同步加进去那两条断言对新列整个是空的**。
- **`EventType` 存 `FullName` 而不是程序集限定名**：AQN 里带着程序集版本号，一次发版就会让库里旧行的类型解析不出来。解析走进程内静态索引（`TypeScanMagic.ScanTypes<NanaEvent>()`，先 `ForceLoadReferencedAssemblies()` —— 业务 Core 常是懒加载，不加载扫出来的事件类型是残缺的，表现成「库里的消息投递不出去」，很难查），`Type.GetType` 兜底。**解析不到 → 置 `Status=3` + Error 日志，绝不静默丢**（多半是 `EventType` 写错或程序集没加载）。
- **`Payload` 是 `NanaEnvelope<T>` 的 JSON，自产自销**：由 Outbox 自己 `Serialize`、自己 `Deserialize`，**Wolverine 从头到尾看不到这个 Json**（重投时 Wolverine 才用**它自己的**序列化器把重建出的信封发上线）。因此完全不需要知道 Wolverine 的 `JsonSerializerOptions`，也就没有「选项漂移导致静默反序列化成默认值」的风险。选项固定成 `new JsonSerializerOptions(JsonSerializerDefaults.Web)`（camelCase + 大小写不敏感），由 `OutboxContractTests` 的 round-trip 钉住。**投递时 `MessageId` 从数据库列回填、覆盖 payload 里的值** —— 它是消费端 `nana:{ServiceName}:{EventType}:{MessageId}` 那把消费锁的去重键，必须活过重投。
- **投递走 `IVivEventPublisher.PublishEnvelopeAsync`（新增的信封版，刻意不叫 `PublishAsync` 重载）**：「原样重发」保留 MessageId / Context / ReDeliverCount / CreatedAt，且**不重新盖 holderId**（投递的是冻结的信封）。⚠️ 不能走内容版：内容版每次新建信封、`MessageId` 重新生成，消费端去重键就没了。**为什么不叫 `PublishAsync`**：与内容版同为一个参数时，调用点写 `PublishAsync<T>(null)` 的 `null` 字面量对两个重载都成立且互不更优 → `CS0121` 二义（实测踩过），换个名字彻底躲开。
- **投递器 `OutboxDispatcher : BackgroundService` 每轮**：① 释放过期租约（`Status=1 AND LeaseUntil <= @Now` → 退回 Pending，崩溃/被杀后卡住的行靠这条复活）② **排空**认领 + 投递（一直认领到认不出为止；只看一批的话积压时投递速度会被轮询间隔卡死）③ 分批清理 `Status=2 AND SentAt < @Cutoff` ④ 等 `OutboxSignal`（最长 `PollIntervalSeconds`，默认 30s）：有提交信号立刻进下一轮，没信号等满兜底间隔。
- **提交后唤醒投递器（快路径）**：`OutboxStore` 入队成功只给**同作用域**的 `OutboxCommitObserver` 打 0/1 标记，`MomoDatabase` 在 `transaction.CommitAsync` **成功之后**才回调 `ITransactionObserver.OnCommitted()` → `OutboxSignal.Notify()`。**绝不能挂在入队里** —— 那一刻行还在未提交的事务中，投递器认领不到，白跑一轮又回去睡。`OutboxSignal` 是容量 1 + `DropWrite` 的 Channel（突发写入自动合并成一次唤醒），超时走带 `TimeProvider` 的 `CancellationTokenSource` 而不是 `Task.WhenAny(Task.Delay, ReadAsync)` —— 后者超时那次会留下悬空的 `ReadAsync` 把下一次 Notify 吃掉，表现为"偶发丢信号"。**只对「写库与投递在同一进程」的宿主生效**：跨进程（API 写、Worker 投）信号打不过去，那里的 `PollIntervalSeconds` 会重新变回真实延迟上界，必须单独配小。
- **`EnqueueWithoutTransactionAsync` 是唯一的例外口子**：显式放弃「与业务写原子」，给补偿脚本 / 离线补数据 / 幂等重放用（背后没有需要一起成立的业务写）。无事务时语句自动提交、落库即可投递，所以**立刻唤醒投递器**并记一条 Warning（"消息发了、业务没成"事后对账时这是唯一线索）；若调用时恰好已开着事务，行为与 `EnqueueAsync` 完全一致（随该事务提交/回滚，仍等 `OnCommitted`）。**不要用 `requireTransaction: bool` 参数的形式** —— 那个 `false` 在 review 里看不见。
- **`AddHostedService<OutboxDispatcher>()` —— 这是本模块对既有约定唯一的刻意破坏**：框架至今从不自己注册 `IHostedService`。但只有 Apex / DeepRed 有 Worker 进程，而 Herta.Api / Coser.Api 也会写 outbox —— 投递器只在 Worker 跑，这些服务的消息就永远发不出去；让每个宿主手工 `AddHostedService` 又违背「一行启动」的姿态。故由配置门控自动注册，凡调 `AddViv` 的宿主（API + Worker）都会跑投递器，与 `AddVivGrpcKestrel` 的配置驱动装配同一姿态。**它是 Singleton，所以不能构造注入任何 Scoped 服务**（`IVivEventPublisher` / `IOutboxRepository` 都是 Scoped），每轮由 `OutboxWorker` 自己 `CreateScope` 去解析。
- **后台异常一律吞掉**：`BackgroundService` 里逃出去的异常在 .NET 6+ 会**直接停掉整个宿主** —— MQ 抖一下整个业务进程跟着死。`OutboxDispatcher` catch 后记 Error 继续下一轮。**真正干活的一轮逻辑在 `OutboxWorker`（可测：`RunOnceAsync` 返回本轮投递条数），它负责报错、不负责吞**（吞是调度层的职责）。
- **失败处理**：投递失败一律先重试，**不区分「MQ 挂了」和「序列化/路由问题」**（两类在这里的处理本来就是同一个）。记 `LastError`（截断到列宽）+ 指数退避（5s 起、×2、封顶 60s、+0~30% 抖动，与 `GenerateExponentialBackoff` 同形），`RetryCount >= MaxRetryCount` 才置 `Status=3` + Error。`OperationCanceledException`（停机）**直接上抛、不消耗重试次数**，租约到期后自然被重新认领。
- **租约兜底**：`LeaseSeconds` 配成 0 或负数一律 `Math.Max(1, ...)` 取 1 秒 —— 租约 0 秒 = 认领的瞬间就过期，多个实例会把同一条消息翻来覆去地投。
- **at-least-once，不是 exactly-once（有意的）**：崩溃 / 租约过期会导致重复投递，这是模式固有的。消费端幂等由业务代码自己负责 —— 框架另给了可选的 Inbox 当工具（见下），但不强制使用。
- **配置**：`VivOptions.OutboxOption` 为 `null` = 不启用。配了 `OutboxOption` 却没有 `NanaOption` / `DatabaseOption` → **启动即抛**（投递的是跨进程事件，缺 MQ 配置根本发不出去；发件箱要靠业务主库原子地存下待发消息）。`AutoCreateTable` 默认 `true`，DDL 本身幂等（`IF OBJECT_ID ... IS NULL` / `CREATE TABLE IF NOT EXISTS`），多实例并发启动安全；关掉走纯手工建表。

#### Inbox（消费端幂等）

- **`IVivInbox` / `InboxStore`**，表 `VivInboxMessage`（`(ServiceName, IdempotentKey)` 复合主键 + `AcceptedAt`）。首次 `true`、重复 `false`（靠唯一约束冲突判定，不是先查后插）。写入走 `ExecuteSqlAsync` 所以并入调用方当前事务 —— 没有外层事务时依然落库（有持久性、没有与业务写的原子性）。`ServiceName` 取入口程序集名，与 `VivConsumer` 那把消费锁的口径对齐。
- **两个重载管的是两件事**：`TryAcceptAsync(long messageId)` 是**消息级去重**，键就是 MessageId，挡的是「同一条消息被投递两次」（发件箱重试 / 租约过期重投 / `RedeliverAsync`）；`TryAcceptAsync(string idempotentKey)` 是**业务级幂等**，键由调用方给，挡的是「同一件事提交了两次」—— 这两次在投递层看是两条不相干的消息（MessageId 不同，甚至一条来自 MQ、一条来自 HTTP 重试），消息级去重对它们完全无感。`VivConsumer.TryAcceptInboxAsync` 继续走 `long` 那个重载。
- **两族键共用一张表，靠前缀分命名空间**：消息级存 `msg:{MessageId}`、业务级存 `biz:{调用方给的键}`，前缀由 `InboxStore` 加、调用方只给裸键。**不加前缀的话数值型业务键会与 MessageId 撞成同一行**（订单号 42 与 MessageId 42 的裸值都是 `42`），表现是另一件不相干的事被静默当成重复跳过，而表里两行长得一模一样、看不出问题。键长上限 200 字符（超了 DB 直接报错，不截断）；`messageId == 0` 与空/全空白业务键都直接 `false`，不进表。
- **键的 scope 是 `ServiceName`，租户不在里面** —— 表与发件箱同属框架表，刻意不实现 `ITenant`、不过 EF。多租户下**调用方要把租户自己拼进业务键**（如 `$"{tenantId}:{orderId}"`），忘了拼就是两个租户共用一把键，后一个的正当业务被静默跳过。
- **⚠️ 业务幂等必须包在事务里用**（HTTP 侧标 `[VivUnitOfWork]`）。没有外层事务时这行插入立刻落库，业务随后失败也不会撤销 —— 键被永久标成「处理过」，客户端重试**全被拒**，而现象看起来像是「系统说他处理过了」。消息级去重没这个问题：它本来就发生在「这条消息已经处理完了」之后。
- **两族共用一个保留期**：`InboxOptions.RetentionDays` 同时是消息去重窗口和业务幂等窗口。业务键通常几分钟就够，搭 7 天一起走无害（表略微大一点），不值得为此拆第二个旋钮。
- **写入端可选，清理端不是 —— 表由框架写就由框架保证它不会无限涨**。`InboxDispatcher : BackgroundService`（同理注册 `IHostedService`），`InboxOptions` 三个旋钮：`RetentionDays`（默认 7，0 或负数 = 不清理）、`BatchSize`（默认 1000）、`CleanupIntervalMinutes`（默认 60 —— 幂等表慢增长，不像发件箱那样要求低延迟，没必要每几秒扫一次）。
- **⚠️ 清理是独立的一条循环，不是折进 `OutboxDispatcher`**：两者启用条件不同 —— Inbox 只要配了 `DatabaseOption` 就注册（`VivRegister.RegisterInbox`），而 `OutboxOption` 未必配（仓库里 6 个有库的服务只有 1 个配了）。折进去的话其余服务永远不会清理，而且是**静默的**，表只会涨。
- **⚠️ 保留期同时就是去重窗口**：行被删掉之后，同一条消息再被投递就会被当成新消息重新处理。所以 `RetentionDays` 要长于「同一条消息最晚可能被重投」的时间窗 —— 消费端退避重试、`RedeliverAsync` 的 `2×(n+1)` 分钟递增、发件箱自身的重试与租约过期重投，得叠起来算。人工把 `Status=3` 的发件箱行捞回来重投属于框架管不到的路径，那种情况本来就不是自动幂等能覆盖的。
- **`InboxOption` 允许缺席**（与其它子配置不同，那些是「为 null = 不启用」）：节点没配就用默认值照常清理，要关掉把保留期配成 0。所以清理器直接注入 `InboxOptions` 而不是 `IOptions<InboxOptions>` —— 节点缺席时后者解析不到，会把宿主直接拖垮；`InboxRegister` 里 `?? new InboxOptions()` 那行就是兜底。
- **清理 SQL 不能照抄发件箱**：表是复合主键，没有单列 `Id` 可供 `Id IN (SELECT ...)` 圈批。SQL Server 走 `DELETE TOP (@BatchSize)`；PostgreSQL 没有 `DELETE LIMIT`，走行值 `(ServiceName, MessageId) IN (SELECT ... LIMIT @BatchSize)`。建表脚本另给 `AcceptedAt` 配了独立索引（复合主键帮不上清理的忙）—— DDL 整份幂等，对已建过表的库也会在下一次启动时补上索引。
- **不做（范围外）**：**延迟入队**（`EnqueueAsync(TimeSpan, T)` —— 现成的 `PublishDelayAsync` 已覆盖「发出去但不立刻到」）。（**Worker 侧类级 `[VivUnitOfWork]` 已补**，见 `### Unit of Work` 的「Worker / 消费者」那条。）

### Database (Momo)

`MomoDatabaseContext` (implements `IMomoDbContext`) uses EF Core for small operations and Dapper for bulk queries (threshold: `EFMaxCount`). `EFAppContext` is created as either read or write — reads randomly select a slave connection, writes always use the master. Entities are auto-scanned via `DatabaseOption.EntityTypeOptions`。**访问失败抛 `VivConnectionException`**（记日志后包装，API 过滤器映射 `-501 DatabaseError`，客户端 Message 用枚举固定文案「数据库操作异常」，实体 JSON / 底层详情只进日志）；`Insert`/`Update`/`Delete` 的 `false` 只表示语句成功但影响 0 行（或入参为空）。`Exist`/`Count`/`Find` 遇库故障不再返回 false/default/-1。`OperationCanceledException` 原样冒泡。回滚失败只记日志，避免掩盖原始异常。`DataAccessCacheBase` Redis 故障当作 miss 回源数据库。

### 慢查询与指标（Redis / Momo 观测性）

两条链原先**只有 Error 级日志、没有任何指标**，`/health` 也只挂了 `self` 一条恒 `Healthy` 的假检查。日志回答「这一次调用怎么了」，指标回答「现在整体怎么样」——下面几件事日志答不了：Redis 一挂 `DataAccessCacheBase` 的容错设计会把全部缓存读压回主库，而每处回源只留一条互不相干的日志、没人去聚合；锁续期循环失败即退出，此后没有任何信号；`EFMaxCount` 的 EF/Dapper 分流看不见。本轮把这三件事变成面板上能直接读的数。

两个 `MomoMetrics` / `RedisMetrics` 都是 `NanaMetrics` / `OutboxMetrics` 那套形状（`MeterName` 常量 + instrument 名常量 + `internal static readonly Meter` + `TagList` 打标签），唯一例外是 Redis 的 `Record*` 做成了 **`public static`** —— 调用点横跨 `Viv.Engine`（`DistributedLockAccessor`）与 `Viv.Momo`（`DataAccessCacheBase`），`internal` 够不着。`Viv.Momo.csproj` 因此补了一条 `InternalsVisibleTo Viv.Momo.Tests`。

| Meter | Instrument | 类型 | 标签 |
|---|---|---|---|
| `Viv.Redis` | `viv.redis.command.duration` | Histogram(ms) | `result`(ok/error) |
| | `viv.redis.errors` | Counter | — |
| | `viv.redis.connection.failed` / `.restored` | Counter | `endpoint` |
| | `viv.redis.cache.result` | Counter | `result`(hit/miss) |
| | `viv.redis.fallback` | Counter | `reason`(cache/lock) |
| | `viv.redis.lock.acquire.duration` | Histogram(ms) | `result`(acquired/timeout) |
| | `viv.redis.lock.renewal.stopped` / `.release.failed` | Counter | — |
| `Viv.Momo` | `viv.momo.query.duration` | Histogram(ms) | `path`(ef/dapper)、`op`(reader/nonquery/scalar/page，dapper 侧另有 insert/update/delete) |
| | `viv.momo.query.slow` | Counter | `path`、`op` |
| | `viv.momo.errors` | Counter | `type`(sqlserver/postgresql) |
| | `viv.momo.batch.path` | Counter | `path`、`op`(insert/update/delete) |

- **埋点分两层，这是本方案的关键划分**。底层命令指标在 `VivRedis` 的 4 个 `ExecuteRedis*` 重载里各包一层 `Stopwatch`（一处收口、覆盖全部命令的耗时与失败，改动只有 4 处；那 4 个重载只拿到 `Func<IDatabase,T>`、**不知道命令名**，所以打不出命令级标签）；业务语义指标只挑真有语义的十几个调用点 —— `DataAccessCacheBase.GetCacheAsync` 的命中/未命中与两处回源、`DistributedLockAccessor` 的取锁耗时与释锁失败、`RedisFactory` 已注册的 `ConnectionFailed`/`ConnectionRestored` 两个回调各加一行。**不做 60+ 个 `IRedisService` 方法的全量包装。**
- **锁续期只在 `RedisService.TryRenewAsync` 里加计数，`LockAutoRenewal` 本身一字未动** —— 尤其那句 `catch (Exception) { break; }` 的语义保持原样。改成持续重试是行为变更，不是观测问题。
- **数据库耗时覆盖全部库访问（手写的大 SQL 也在内）**：EF 全量走 `DbCommandInterceptor`（`MomoMetricsCommandInterceptor`，六处 EF 官方扩展点覆写，耗时取 `CommandExecutedEventData.Duration`，**不需要自己起 Stopwatch、也没有跨 `Executing`/`Executed` 的状态**）；Dapper 侧 `MomoDatabaseContext` 里 **34 条命令一个不落**，全套在 `QueryTelemetry.Measure` / `MeasureAsync` 的 `finally` 里（`path=dapper`，`op` 取 `page` / `scalar` / `reader` / `insert` / `update` / `delete` / `nonquery`），含 Outbox 走的 `ExecuteSql*` 与 10 个原生 SQL 逃生口。口径是 `op=scalar` 两边**不是一个意思**：ef 的来自 `ExecuteScalar`（单个标量值），dapper 的指单行读（`QueryFirstOrDefault` 一族，底层其实是 `ExecuteReader`）。`FindScalar<T>(sql)` 的实现与 `FirstOrDefault<T>(sql)` 逐字相同，所以两者同标 `scalar`，不按调用方意图去分。
- **样本数跟真实 SQL 条数走，不跟调用次数走**：批量 `Insert` 是按 `EFMaxCount=200` 分页后的条数、`ExecuteSqlList` 一个 item 一条、`DapperBatchUpdate` 一条 UPDATE 一份样本（**刻意不包整个循环** —— 包了的话样本耗时随实体总数线性膨胀，恰好把「某一条 UPDATE 慢」这个信号盖掉）；唯一的例外是分页，它的 count 与 list 两条命令合成一个样本。`Measure` 把 `BeginTransaction` / `Commit` 留在测量体之外 —— 那是 BEGIN/COMMIT 的往返，以 `op=nonquery` 进直方图就是两回事。
- **记录放 `finally` 而不是成功之后**（相对上一版分页实现的有意改变）：超时与连接断恰恰是最慢的那一类，只在成功时记的话它们全都看不见。`Measure` 只被调用一次，不引入新的 `SynchronizationContext`，事务边界不受影响。
- **为什么是助手而不是逐点内联 `Stopwatch`**：`path` / `op` 两处手抄点从 34 个降到 0 个 —— 抄错是编译通过、跑起来只是少一块数据的静默失效。助手住在 `QueryTelemetry`（`Record` 本来就住那儿），只做「拿表量一段委托」，不含任何 Dapper 知识，`path` 仍是参数。
- **为什么不去包 `EFAppContext.DbConnection`**：那是理论上「一处改全覆盖」的写法，但要写约 30 个纯委托成员、130 行 ADO 样板，还带两个真风险 —— `IDbCommand.Transaction` 必须原样委托（`ExecuteSqlList` 自建事务那条路会把 EF 的事务对象设到 Dapper 命令上），且必须真包成 `DbCommand` 而不是只包 `IDbCommand`（Dapper 的 async 路径靠 `cmd as DbCommand` 分流，退化成 `IDbCommand` 会让每条异步 Dapper 调用**悄悄回落到同步执行**）。`VivRegister.cs` 里那段被注释掉的 `RedisFactory.GetConnectionAsync()` 接线已顺手删掉，它指向的正是这条被否掉的路。
- **失败计数一处收口**：`MomoDatabase.WrapDatabaseException` 里加一行 `RecordError(connType)`，45 个调用点零改动；`EFMaxCount` 分流则在 `MomoDatabaseContext.cs` 的六个切换点各加一行 `RecordBatchPath`。
- **慢查询的判据只有一份**：`Viv.Momo/QueryTelemetry.cs`（公开 —— `EFAppContext` 的公开构造函数要收它；计划里原打算 `internal`，那会和 **CS0051**「internal 类型不能出现在 public 构造函数参数表里」撞上）。EF 拦截器与 34 条 Dapper 命令都走它的 `Record(path, op, elapsedMs, sql)`（Dapper 侧经上面那两个助手）：先记耗时，再比 `DatabaseOptions.SlowQueryThresholdMs`，超了记 `query.slow` 并记一条 Warning（SQL 截到 200 字符，空串记成 `<none>` 而不是留白）。实例由 `MomoDatabase` 建（`_logger` 与阈值都是现成字段），随 `EFAppContext` 构造参数下发 —— 所以**拦截器不是静态单例**，与指标类那种无脑照抄的模板不一样。
- **`MomoMetrics` 保持纯静态指标类，不放日志逻辑、不接 logger 参数**：阈值与日志是「谁来记」的事，指标是「记什么」的事。混在一起之后它就不再是那个可以对着 `NanaMetrics` 抄的模板了。

**健康检查**（`Viv.Engine/HealthChecks/`，`VivRegister.RegisterHealthChecks` 注册）：

- `RedisHealthCheck`（`GetConnectionAsync()` → `PingAsync()`）与 `DatabaseHealthCheck`（按 `DatabaseSource` 开一条新连接跑 `SELECT 1`）都返回 `Unhealthy` 说结论，不把异常甩出去 —— 甩出去整个 `/health` 变 500，反而看不出是哪一项挂了。按配置条件挂：Redis 那条仅在 `CacheOption.CacheProviderType == Redis` 时、库那条仅在 `DatabaseOption != null` 时。
- **⚠️ `DatabaseHealthCheck` 只能构造注入 `IOptions<DatabaseOptions>`，绝不能注入 `IMomoDbContext`** —— `AddCheck<T>` 用 `ActivatorUtilities.GetServiceOrCreateInstance<T>(sp)`，而那个 `sp` 是**根** provider：从根解析 Scoped 的 `IMomoDbContext` 会拿到跨请求共享的实例，正是 `LocalEventBus` 当初绕开 `IServiceProvider` 的那个坑。`IOptions<T>` 是 Singleton，安全；顺带也躲开了 EF 模型初始化（本身是个慢操作，放在健康探测里会被放大）。
- **两条都打 `ready` 标签、不打 `live`**：`/alive` 的谓词是 `Tags.Contains("live")`，所以 Redis 挂了不会让编排系统重启进程；`/health` 走默认谓词（全部检查），真挂了才变红。
- **`mqtt` 与 `rabbitmq` 是两条不同的依赖**：`MqttHealthCheck` 判设备接入的 MQTT（`MqttOption`，只读 `IsConnected`，不主动探），`RabbitMqHealthCheck` 判消息总线（`NanaOption`）。后者以前**完全没有** —— MQ 挂了 `/health` 照样绿。
- **`RabbitMqHealthCheck` 是唯一带构造参数的**：用 `NanaOptions` 现拼一条 AMQP 连接、握手成功才判健康，用完立刻关。**不复用 Wolverine 手里那条连接** —— 它在 `Wolverine.RabbitMQ.Internal` 里、是包内部实现，升级就断；而且缓存一条再读 `IsOpen` 也不准，那条连接自己会重连，重连窗口里 `IsOpen=false` 但 broker 其实好好的。代价是上面那条「不新增任何 `PackageReference`」在这里破了一次：`Viv.Engine` 显式引了 `RabbitMQ.Client`（版本与 `WolverineFx.RabbitMQ 6.42.0` 实际解析到的一致，不多引入任何程序集）。
- **rabbitmq 的注册条件是 `NanaOption != null`**：只写不投的宿主（`OutboxOption.EnableDispatcher = false`，投递交给 Worker）按 `RegisterOutbox` 的校验本来就不该有 `NanaOption`，那种宿主没连 broker，无条件挂上去只会得到一个永远红的假故障。**也不能用 `AddCheck<T>()`** —— 那个重载在根 provider 上建实例，而 `NanaOptions` 是 `Register()` 直接传进来的实例、没有进 DI，只能 `AddCheck(name, new RabbitMqHealthCheck(options.NanaOption), tags: ["ready"])`。
- **⚠️ 两个类放在 `Viv.Engine/HealthChecks/` 而不是 `Viv.Redis` / `Viv.Momo`（与原计划的偏差）**：那两个项目是纯 `Microsoft.NET.Sdk`、**看不到 `IHealthCheck` / `HealthCheckResult`**（没有 `FrameworkReference Microsoft.AspNetCore.App`、`Directory.Packages.props` 里也没有 HealthChecks 的包引用）。放进 `Viv.Engine` 保住了「不新增任何 PackageReference」这条，代价是位置与直觉不符 —— 找它们去 Engine，别在 Redis / Momo 里翻。
- **接线**：`Viv.Aspire.ServiceDefaults/Extensions.cs` 的 meter 列表补 `.AddMeter("Viv.Redis")` 与 `.AddMeter("Viv.Momo")` —— **不加的话指标建了也没人采，表现是「什么都看不到」，很容易误判成埋点没生效**。同一个文件的 `MapDefaultEndpoints` 去掉了 `if (app.Environment.IsDevelopment())`，`/health` 与 `/alive` **全环境都 map**（端点定义与谓词一字未动）；原先两个端点只存在于开发环境。`AddHealthChecks()` 重复调用是安全的（内部 `TryAddSingleton` + `Configure` 追加），与 `AddServiceDefaults()` 里那次不冲突。
- **顺手删掉的死代码**：`VivServiceDefaultExtensions.cs`（`AddVivServiceDefaults` 零调用点，且**只管 Tracing、没有 `WithMetrics` / `AddMeter`** —— 哪天有人改用它，两个 `AddMeter` 会静默消失）。
- **测试的边界**：单测证明的是「`Record*` 被调用时指标出得来、标签对、仪器名稳定」与「`QueryTelemetry` 的阈值分支 / SQL 截断 / `Measure` 助手记在 `finally` 且原异常原样上抛」，**不是**「`ExecuteRedisAsync` / EF 拦截器 / 34 个 Dapper 执行点真的调了它」—— 仓库没有连真 Redis / 真库的默认测试基座，与 Outbox / Inbox / 软删除那几轮是同一条边界，别把那些单测当成端到端验证。埋点接线只有手工验：Aspire 面板确认两个 meter 有数据、分页接口出 `path=dapper op=page`、EF 谓词查询出 `path=ef`、阈值临时调 1 看 `query.slow` 涨且日志里出现 `path:dapper op:nonquery`（改动前这里只会有 `op:page`）、停掉 Redis 看 `/health` 变红而 `/alive` 保持绿且 `fallback` 开始涨。`VIV_CONTAINER_TESTS=1` 跑一次 `NamingIntegrationTests` 能真走到批量 `InsertAsync`、`FindAsync` 与自建事务那几条路 —— 断言全在数据上、不看指标，但能确认改造没把执行路径弄坏、也没 NRE。

### 指标读取（IVivMeter）

上一节把数推给了 OTel，面板上能看，但**框架自己读不回来** —— 运维想「出故障了，从现在开始重新数」没有入口。`IVivMeter`（`Viv.Contracts.Abstractions`，实现 `Viv.Engine/Metrics/VivMeter.cs`）补的就是这个：`Meters`（收上账的 meter 名，用来一眼确认 listener 挂没挂上）、`Snapshot()`（当前读数，`Viv.Contracts.Abstractions/Models/VivMeterSnapshot`）、`Reset()`（清零并返回清零前的快照）。

**`System.Diagnostics.Metrics` 是只写的**，这一条决定了整个功能的形状：`Meter` / `Counter` / `Histogram` 只负责把测量值推给监听者，producer 自己读不到记了多少，也没有 reset API（`MetricCollector<T>` 只存在于 `Microsoft.Extensions.Diagnostics.Metrics.Testing` 这个测试包里，不在 BCL）。所以框架常驻一个 `MeterListener` 自己在读侧收一份账，`Snapshot` / `Reset` 读写的都是这一份。**加新 meter 只要名字以 `Viv.` 开头就自动纳入，不必改 `VivMeter`** —— 按前缀过滤而不是维护 meter 名单，名单那种写法会在新人加 meter 时静默漏收。

四个 `XxxMetrics` 类**一行未动**，写路径零改动。收账这边有三处值得记：

- **热路径靠 `EnableMeasurementEvents(Instrument, state)` 塞进去的那个 state**，而不是在回调里查字典 —— 文档里 `state` 的用途就是「会原样回传到测量回调上」，字典只留给 `Snapshot` 的枚举。顺带 `Kind` 也挂在 state 上，回调里一次强转拿全，不再查表。
- **七种数值类型全注册**（byte/short/int/long/float/double/decimal，各自转 `double`）。只注册 `long` / `double` 的话，将来有人建个 `Counter<int>` 会**静默收不到** —— 正是本仓库反复踩的那种「编译通过、跑起来只是少数」。
- **`Instrument` 没有公开的类型标识**（`IsObservable` 只能给 observable / 非 observable 这一刀，`InstrumentType` 在公开 API 里不存在），判 `Kind` 只能拿 `GetType().GetGenericTypeDefinition()` 跟 `Counter<>` / `Histogram<>` / `Gauge<>` / `ObservableGauge<>` 挨个比。只有 **Gauge 一族算水位**（覆盖），其余 Counter / UpDownCounter / ObservableCounter / ObservableUpDownCounter 一律按累计读，与 OTel 对这几类的归类一致 —— 别写成「observable 就覆盖」，`ObservableCounter` 是单调累计量，压成瞬时值就错了。

- **Gauge 不会主动推数，得显式拉**：`Snapshot()` 里先 `RecordObservableInstruments()` 再读，否则水位永远是上一次的值。这个调用跑在调用方线程上（管理后台的请求线程），所以第一方的 gauge 回调要廉价且纯 —— `OutboxMetrics` 那两个 `Volatile.Read` 没问题，将来谁写一个查库的 gauge，管理后台的读接口就会跟着卡。
- **`MeasurementsCompleted` 要把序列摘掉**（`Meter.Dispose()` 之后测量是**静默失效**的，`Add` 不抛也没人收）。不摘的话留在账上的就是一条冻在最后一帧的值，管理后台把它当当前值展示，永远不动也永远不报错 —— 正是仓库明确厌恶的那种静默失效。摘掉之后它从 `Meters` 和快照里消失，是个看得见的信号。
- **序列匹配按标签键、不按位置**。按位置比就等于把「同一个仪表的每个调用点标签顺序必须一致」变成一条隐式契约，哪天有人写成 `{op, path}` 就会静默多出一条各记一半的重复序列。代价是每条测量多一层小循环，标签都是低基数枚举（每个仪表最多十几条序列），可以忽略。回调收到的 `tags` 是 span、出了回调就作废，所以标签只在建序列时 `ToArray()` 拷一次。
- **清零不清不掉 OTel 那份账**（用户已拍板）。要让面板跟着归零只有两条路，都不走：把仪表换成 Observable —— 但**直方图没有 Observable 版本**，三条耗时分布会整个退化成单值；运行时重建 `Meter` 实例 —— 实测 `Meter.Dispose()` 之后 `Add` 静默不抛，失效完全无声，且导出端会看到时间序列断裂。所以 `Reset()` 返回的快照是清零**之前**那一刻的，水位类仪表在里面是当前水位而不是 0，它没撒谎。
- **注册是 `services.AddSingleton<IVivMeter>(new VivMeter())`，不是 `AddSingleton<IVivMeter, VivMeter>()`** —— 后者要等第一次有人解析它才起来，而 `MeterListener` 只收「起来之后」的测量、历史补不回来，之前的数全丢。`VivMeter` 实现 `IDisposable` 在内部释放 listener，MS DI 会随宿主关闭一起收掉。

两条边界要跟运维讲清楚，否则数会被读歪：**这是当前进程的视图**（多副本下每个实例各一份，跨实例汇总仍归 OTel 面板管，别把单副本的数当全局），以及**计数活在进程内存里，重启即归零**。口径是「自组装起（`AddViv` 那一刻）」，不是进程生命周期也不是某个时间窗口。

`VivMeter` **不给 HTTP 端点** —— 管理后台的控制器由业务自己在 `Viv.Coser.Api` 写，按那边的鉴权与路由风格来。

⚠️ 收账口径（`Viv.` 前缀）与 **OTel 的导出白名单是两回事**：`Viv.Aspire.ServiceDefaults/Extensions.cs` 里是手写死的四条 `.AddMeter("Viv.Xxx")`。以后谁新建一个 `Viv.` 开头的 meter，管理后台看得见、Grafana 看不见。要一致就把那边也改成前缀式，别只改一边。

### 链路追踪（自建 span）

Aspire 给的是**传输层**：OTLP 导出、dashboard、跨服务串联（`traceparent` 由 `AddAspNetCoreInstrumentation` + `AddHttpClientInstrumentation` 自动带上）。缺的是**通用库的 span** —— 一个请求进了 Apex.Api，瀑布图上只有一条 HTTP span，看不见它查了哪几次库、拧了几次 Redis。这一节补的就是这个。

源名与 `ActivitySource` 放在 **`Viv.Contracts/VivTracing.cs`**（项目根，与 `LockKeyMagic` 并排；与 `VivHeaderContract` 同一个考虑 —— 跨层共用的字符串只留一个来源）。`Viv.Contracts` 是 net10.0，`ActivitySource` 在共享框架里，**不新增任何包**，与 `Meter` / `MeterListener` 同理。

**四处 span 都包在既有的收口上，没有一处是新开的路：**

| 位置 | span | 为什么是这儿 |
|---|---|---|
| `QueryTelemetry.Record` | `db.query`，标签 `path` / `op` / `db.statement` | EF 与 Dapper 两条路的耗时都汇到这一个方法，加一次等于两条路全覆盖 |
| `VivRedis` 的 4 个 `ExecuteRedis*` 重载 | `redis.command`，标签 `op` / `result`(ok/error) | `RedisService.cs` 里几十个业务方法全从这四个过 |
| `NanaEventPublisher` 的 4 个发布方法 | `mq.publish`，标签 `event` / `delay.ms`（仅延迟版） | 四个方法就是 `IVivEventPublisher` 的全部出口，加一次等于发布侧全覆盖 |
| `Extensions.cs` 的 `.AddSource("Wolverine")` | 消费侧 span | Wolverine 自带，生产侧代码一行不用动 |

- **`db.query` 是「补记」不是「包一段」**：`Record` 在命令跑完之后才被调（EF 从 `CommandExecutedEventData.Duration` 拿耗时，Dapper 从 `Measure` 的 `Stopwatch` 拿），所以起止时间都得自己给 —— 用带 `startTime` 的重载起一个，再 `SetEndTime` 收在当下。⚠️ 两个参数的类型不一样，不是笔误：`StartActivity` 收 `DateTimeOffset`、`SetEndTime` 收 `DateTime`。**忘了往前推 `startTime` 的话 duration 恒为 0**，而 span 照样出得来、标签照样对 —— 最难看出来的一种，`QueryTelemetryTests` 里有一条专钉它。没有监听者时用 `HasListeners()` 早退，省的是白建一个 `ActivityTagsCollection`。
- **`redis.command` 的 `op` 走 `[CallerMemberName]`**：`ExecuteRedis*` 各加一个可选参数，拿到的是**调用方 `RedisService` 的方法名**（`SetAsync` / `HashGetAll` / `KeyDelete` …），编译期常量，几十个调用点一个都不用改。
- **不放 key 标签**：key 里带租户数据，写进 trace 就跟着导出到 dashboard 与任何后端了。现有 `viv.redis.command.duration` 也只有 `result` 没有 key，口径一致。
- **`mq.publish` 的 Kind 是 `Producer`**，`db.query` / `redis.command` 是 `Client` —— 瀑布图上「我们主动往外发」与「发出去等对方回」分得开。有 `Activity.Current` 时它就是父，所以 **HTTP 里发的消息挂在同一条 trace 下**（有测试钉死 `TraceId` / `ParentSpanId` 都对上）；没有（后台线程）时自成一条根 span。延迟版多一个 `delay.ms` 标签，不延迟的不带 —— 否则分不出哪些是延迟发的。
- **只有发布侧发 span，发件箱刻意不发**：`OutboxDispatcher` 跑在 `BackgroundService` 自己的作用域里，`Activity.Current` 是 `null`、与入队那一刻早已脱节，硬发一条只会是条没有来处的根 span。**溯源改走表里那两列**（见 `### Outbox（发件箱）`）。`NanaLocalEventPublisher` 也不发 —— 它走的是 Wolverine 本地队列，消费/发送两侧都已被 `AddSource("Wolverine")` 覆盖。
- **span 名是常量，区分信息走标签**，不按调用次数分配字符串、也不制造高基数 span 名。采样走默认 `ParentBased(AlwaysOn)` 全采，尾部 / 比例采样是独立一件事。

⚠️ **`AddSource` 是一份手写死的名单，与上面 `.AddMeter("Viv.Xxx")` 同形**：新起一个 `ActivitySource` 不改 `Viv.Aspire.ServiceDefaults/Extensions.cs` 就收不到，表现是「埋点明明写了，dashboard 上什么都没有」。`AddSource(builder.Environment.ApplicationName)` 那条是 Aspire 模板默认、当前收不到东西，保留 —— 主机将来按服务名发自建 span 会用上。

`Viv.Aspire.ServiceDefaults` 为此加了**本项目唯一一条 ProjectReference**（指向 `Viv.Contracts`，取 `VivTracing.SourceName`，名单写成字面量改源名时两边会静默对不上）。方向是对的（Vivian → Banshee；CLAUDE.md 那条约束是「框架不引用 Aspire」，反向不成立），也不构成循环。代价是它从此不再是通用的 Aspire 模板项目 —— 但它本来就已经只给这一个仓库用。

**不引 `OpenTelemetry.Instrumentation.EntityFrameworkCore` / `.StackExchangeRedis`**：两个都只有 beta（最新 `1.19.0-beta.1`），而仓库其余 OTel 全钉在稳定 `1.19.x`（exporter / hosting 1.19.1，instrumentation 1.19.0，见根目录 `Directory.Packages.props`）。更主要的是上一轮刚在这两处各建了一个收口，引包等于同一件事做两遍 —— `MomoMetricsCommandInterceptor` 已经是一条覆盖全部 EF 命令的 `DbCommandInterceptor`，官方那个订阅 EF 的 `DiagnosticSource`，两个并行跑会让同一条 SQL 出两份数据、两套标签口径。Redis 那个包还要求启动时就有一个活的 `IConnectionMultiplexer`，而 `RedisFactory` 是静态 `Lazy`、首次使用才建，`AddServiceDefaults()` 又跑在 `AddVivConfig()` 之前 —— 那个时点既没有 `VivOptions` 也没有 `IRedisService`。代价说清楚：自建 span 的属性**不按 OTel 语义约定**（没有 `db.system` / `db.operation`），将来接 Grafana 数据库面板或 APM 厂商时认不出来；真要接了再引那两个包也不冲突，只是会重复。

**不做（范围外）**：gRPC 客户端埋点（`AddVivGrpcClient` 目前零生产调用方，`Extensions.cs` 里那行注释留着）；框架自有语义的 span（消费锁、本地事件分发、发件箱认领 —— 那是第三层）。另外一条**既有的**口子：EF 命令抛异常时走的是 `CommandFailed` 而不是 `Executed`，所以失败的 EF 命令既不进指标也不出 span。

**测试的边界**：单测钉的是「`Record` / 发布方法发出的 span 名字 / 标签 / **时长** / **父子关系**」与「没监听者时不炸」，**不是**「`ExecuteRedis*` 真的发了 span」—— 那要连真 Redis，仓库没有那条测试基座。接线只有手工验：Aspire 起来打一个既查库又读缓存的接口，那条 HTTP span 下应该挂出若干 `db.query` 与 `redis.command`（点开一条看 `path` 是 `ef` 还是 `dapper`、**duration 不是 0**）。消费侧那条线**已经实测过**：Coser 定时任务发的消息，同一条 traceId 在日志里从 `Enqueued for sending ... to local://durable/` 一路串到 `Enqueued for sending NanaEnvelope\`1#... to rabbitmq://exchange/TestApexExchange`；`Wolverine.Runtime.WolverineTracing.ActivitySource.Name` 也经反射确认就是 `"Wolverine"`（不是从 DLL 字符串表猜的，不用再去试 `"Wolverine.Diagnostics"`）。⚠️ 单独 `dotnet run` 跑服务时 `OTEL_EXPORTER_OTLP_ENDPOINT` 不会被注入，**什么都不会导出**，别当成埋点没生效。

### 读过滤器（`IMomoDataFilter` + `IDataFilter`）

**一条过滤器就是一个类** —— 实体实现 `ISoftDeleted`（`bool IsDeleted` + `DateTime? DeletedAt`）就**自动**获得读侧过滤，业务代码不必再手写 `&& !x.IsDeleted`。这是纯数据层行为，与实体审计同族。内置两条：`TenantDataFilter`（`ITenant` 实体）与 `SoftDeletedFilter`（`ISoftDeleted` 实体）。

| 位置 | 内容 |
|---|---|
| `Viv.Momo/Interface/IMomoDataFilter.cs` | 契约：`Name` / `AppliesTo(Type)` / `CanApply(EFAppContext)` / `IsDisabled` / `BuildExpression(EFAppContext, Type)` / `BuildSqlCondition(context, 方言, 参数字典)` |
| `Viv.Momo/DataFilter/` | `TenantDataFilter` + `SoftDeletedFilter`（两条内置）+ `MomoDataFilters.All`（静态清单）+ `DataFilterSwitch`（开关实现）+ `DataFilterExpression`（表达式小工具） |
| `Viv.Contracts.Abstractions/IDataFilter.cs` | 业务侧开关契约，实现是 `DataFilterSwitch` |

加一条过滤器**只动两处**：写一个实现类、挂进 `MomoDataFilters.All`。`EFAppContext` 建模型与 `MomoDatabaseContext` 拼按主键 SQL 都只遍历清单，不认识具体是哪几条。

**两处生效**：EF 谓词查询（`FindAsync<T>` 谓词版 / `FindListAsync<T>(谓词)` / `Exist` / `Count` / `SingleOrDefaultAsync`）走全局查询过滤器（遍历 `AppliesTo && CanApply`，逐条 `HasQueryFilter(filter.Name, filter.BuildExpression(...))`）；框架自己拼 SQL 的 `Find<T>(id)` / `FindAsync<T>(id)`（`SqlMagic.GetFindSqlTemplate`）跟着逐条 `BuildSqlCondition` 拼 WHERE（PG 的布尔列是 `= false`，布尔字面量不能跨方言写死）。

- **⚠️ 多条过滤器必须都用具名重载**：EF Core 10 的 `HasQueryFilter(string, LambdaExpression)`。**单参重载是替换语义** —— 同一个实体先加租户再加软删除，只会剩最后一条，而且编译通过、跑起来只是少挡了一边。Key 就是 `IMomoDataFilter.Name`（`"tenant"` / `"softdelete"`）。**既有测试差点没看出来**：`TenantFilterTests` 原来断言的是 `GetDeclaredQueryFilters()` 的 null / 非 null，而 EF Core 10 对「一条过滤器都没有」的实体返回**空集合而非 null** —— 判 null 恒假、判非 null 恒真，两条断言都是空的。现已改成按 Key 断言（`Contains("tenant")` / `Empty` / `DoesNotContain`），别改回去。
- **🔴 过滤器表达式必须引用 `EFAppContext` 的实例成员，绝不能捕获外部对象当常量** —— 这里踩过一次大的。原先写的是 `Expression.Constant(_tenantAccessor)` 再一路取 `.Current.SubjectId`，注释还写着「EF 每次查询重新求值」；实测是假的：**EF 把这种「不依赖当前上下文」的子树在建模型/编译查询时就求值掉，直接烘进缓存计划**。表现是过滤条件永远停在该查询形状**第一次编译**时的取值上，换请求、换租户都不变，而且 `ToQueryString` 里写死成字面量（`CAST(7 AS bigint)`）一望即知。**这等于租户隔离一直没生效**（那个 bug 早于本轮的开关改动）。现在一律经 `DataFilterExpression`：`Expression.Constant(context, typeof(EFAppContext))` 再取属性 / 调 `IsDataFilterDisabled`，EF 才会把它参数化并在每次查询时用**当前**上下文重求值。想验证就 `queryable.CreateDbCommand()` 把 `@ef_filter__*` 几个参数的真实取值打出来 —— 断言 SQL 里出现过 `IsDeleted` / `TenantId` 是没用的，那两个列在 SELECT 投影里本来就有，过滤器整条没了照样绿。`DataFilterTests` 里按参数值断言的几条钉死这点，别退回常量形状。
- **顺带一个口味问题**：EF 从**属性访问**推导参数名（`@ef_filter__CurrentTenantId`），遇到**方法调用**推不出来、直接叫 `@ef_filter__p4`。所以 `IsDataFilterDisabled(...)` 那一条在 SQL 里是 `pN`。值是对的（有测试按值断言切换生效），只是名字难看 —— 别去「修」它，把开关做回逐过滤器的属性就等于把 `EFAppContext` 重新绑死在具体过滤器上。
- **开关 `IDataFilter`**（`Viv.Contracts`，实现 `Viv.Momo/DataFilter/DataFilterSwitch.cs`）—— 泛型参数是**过滤器类本身**。返回 `IDisposable`，`using` 包起来即可放行，**释放时恢复到进入之前的取值**，所以可嵌套。状态在一个静态 `AsyncLocal<HashSet<Type>?>`（关掉的过滤器集合），因此天然按请求 / 按作用域隔离，不会串线程。用法：

```csharp
using (_dataFilter.Disable<SoftDeletedFilter>())
{
    var row = await _db.FindAsync<Order>(id);   // 这行能看到 IsDeleted = 1 的行
}

using (_dataFilter.Disable<TenantDataFilter>())   // 跨租户读，只在自己清楚要读全量时用
{
    var all = await _db.FindListAsync<Order>(x => x.Status == 1);
}

// 一次关多条用 Scope()：一个句柄管全部，释放时整份恢复，不用管释放顺序。
// 关的动作在调用当下生效，Dispose 只负责恢复；另有按 Type 的重载，运行期拼的集合也能关
using var scope = _dataFilter.Scope();
scope.Disable<SoftDeletedFilter>().Disable<TenantDataFilter>();
var everything = await _db.FindListAsync<Order>(x => x.Status == 1);
```

- **框架内部走静态入口 `DataFilterSwitch.Disable(Type)` / `IsDisabled(Type)`**（`internal`）—— `MomoDatabaseContext` 拼按主键 SQL 时要读它，为这个给它构造函数加注入参数会牵动全仓三个构造点，不划算。泛型那对只给业务用。顺带躲开两个 C# 限制：实例成员与静态入口只在 `static` 上不同会 **CS0111**，所以静态的换签名；类名也**不能叫 `DataFilter`** —— 命名空间 `Viv.Momo.DataFilter` 会在 `namespace Viv.Momo` 里把类型 `DataFilter` 遮住（`SqlMagic.cs` 就在那儿），**CS0118**，与文档里 `LocalEvent` / `LocalEvents` 那个坑同形。
- **语义是「关掉了吗」不是「开着吗」**：EF 表达式写成 `关掉了 || 没删`（`Expression.OrElse(disabled, Expression.Not(isDeleted))`），租户那条是 `关掉了 || 无上下文 || TenantId == 当前`。写成「开着 && 没删」时，开关一开就什么都不过滤、一关反而全过滤 —— 极性整个倒过来。`DataFilterTests` 里有一条把模型里的表达式编译出来直接对 POCO 跑的测试钉死方向。
- **无上下文照样过滤，与租户那条刻意相反**：租户过滤是「不知道是谁所以别猜」（`accessor.Current == null` 就不过滤，免得静默搞坏后台任务），软删除没有这层歧义 —— `IsDeleted = 1` 就是删了，Worker / 消息消费 / 后台任务同样不该看见。所以它无条件生效（`CanApply` 恒 true），也不依赖 `VivLocator` 是否就绪。Dapper 那条同理：无租户时 `BuildSqlCondition` 返回空串，不会凭空拼一个 `TenantId = 0` 进去。
- **⚠️ `Update<T>` / `UpdateAsync<T>` 必须显式放行**：它们要 `Find` 出库里那一份来跑 `CopyProtectedValues`，被过滤挡住就落到「拿不到 → 跳过保护」，入参 DTO 上的 `CreatedAt`/`CreatedBy`/`TenantId` 默认值直接落库（`TenantId = 0` 会把行搬走、此后被全局过滤器藏掉，正是审计那轮修掉的形状）。现在这两处用 `using var filterScope = DataFilterSwitch.Disable(typeof(SoftDeletedFilter));` 包住取行语句 —— **不用 `IgnoreQueryFilters`**，因为 `T` 只约束到 `IEntity`、不是 `class`，`context.Set<T>()` 编译不过。这把开关**只放行软删除，租户那条照旧生效**，跨租户改写仍被挡住。
- **不覆盖（有意，不是遗漏）**：① **业务交整条 SQL 的 12 处逃生口**（`PageAsync` 分页 / `FindList<T>(sql)` / `FirstOrDefault<T>(sql)` / `FindScalar`）—— 框架无法安全改写任意 SQL，硬塞 `WHERE` 撞上子查询 / JOIN / CTE 就不可靠且**错误是静默的**，与 `### Multi-tenancy` 里「原生 SQL 重载由调用方自持 SQL」同一立场。**代价是口径分裂**：同一实体「详情挡住了、列表没挡」，想挡得在 `GetSqlQuery()` 里自己写 `AND IsDeleted = 0`。② **`DataAccessCacheBase` 缓存层**（第三套读路径，缓存桶不经过 EF）。各仓储的 `SoftDeleteAsync` 都调了 `RefreshAsync(key)` 清键，写路径是闭的；本轮不改。③ **写路径**（`SoftDelete<T>` / `Delete<T>`）—— 软删除本就该能删已删除的行。

### Schema sync（按实体生成建表/改表 SQL）

**不要再手写 DDL** —— `Viv.Momo/Sync/SchemaSynchronizer.cs` 是一条既有的完整流水线（反射 → 预期 Schema → 查 `INFORMATION_SCHEMA` → Diff → DDL），SQL Server 与 PostgreSQL 双方言：

| 步骤 | 方法 |
|---|---|
| 扫 `EntityTypeOptions` 配置的命名空间里的 `IEntity` 实现 | `ScanEntityTypes` |
| 反射 `[Table]`/`[Column]`/`[Key]`/`[StringLength]`/`[NotMapped]`/`[DatabaseGenerated]`/`[Precision]`，自动跳过导航属性 | `BuildExpectedSchema` |
| 查 `INFORMATION_SCHEMA.TABLES` + `COLUMNS` | `FetchActualSchemaAsync` |
| 表名/列名去下划线 + 忽略大小写匹配；列比类型 + 可空性 | `Diff` |
| `CREATE TABLE` / `ADD COLUMN` / `ALTER COLUMN` / `DROP TABLE` / `DROP COLUMN` | `GenerateDdl` |
| 人读的差异报告（`+` / `-` / `~`） | `GenerateReport` |

入口是 `IMomoDbContext.SyncTableAsync(allowDrop, allowAlterColumn)` —— **两个门都默认关**，所以默认行为只有「建缺失的表、加缺失的列」，不改不删。

**同步不由启动触发，改由 Toolbox 的 `initviv` 命令执行**（`Viv.Toolbox/Commands/Basic/Cmd_InitViv.cs`）。`RunVivApi` / `RunVivWorker` / `VivAppBuilder.StartAsync` 一概不碰表结构 —— 原先那个由 `DatabaseOptions.SyncTableOnStartup` 门控的启动钩子 `VivStartupSchemaSync` 已删除，配置项也一并删了，所以仓库里现在**没有「服务启动时自动改表」这条路径**。

工具连的是 `viv_apex_master`（`EntityTypeOptions` 指 `Viv.Entity.Database.Apex`），所以这条命令同步的是 Apex 域的表；换库要改 Toolbox 的 `appsettings.json`。

命令失败会打印错误并返回退出码 1。启动钩子那版是吞掉异常只记日志（怕把启动拽下来），命令是你主动敲的，得看得见结果。

开发期实体仍是唯一事实来源、DB 跟着走，只是触发时机从「服务启动」挪到了「手工敲一条命令」。生产期改表结构照旧交给迁移脚本。

- **🔴 主键判定必须含 `Id` 约定**（`IsPrimaryKeyProperty`）：全仓实体一律继承 `EntityBase`，`[Key]` 只标在基类的 `long Id` 上（EF 也靠约定认主键）。**只认特性、或只认约定，都不可取**：约定那条不能省，否则一旦有实体脱离 `EntityBase` 就生成出**一个主键都没有**的表，而 `_primaryKeys = ["Id"]` 那套 Id 定位全靠它；特性那条也不能省，否则显式 `[Key]` 的非 `Id` 主键（如 `SyncAttributedRow`）会漏。**刻意不实现 EF 的 `{类名}Id` 约定** —— `AtUserRoleRelation.UserId` 这类是外键，按那个约定认会把外键标成主键。
- **🔴 `GenerateDdl` 默认不发 `ALTER COLUMN`**（`DiffType.Modified`，需构造时显式 `allowAlterColumn: true`）：这个判据对现有库**几乎全是误报** —— 预期侧按 `nonPkNullable = true` 认为「除主键外全 NULL」、string 无 `[StringLength]` 就是 `nvarchar(max)`，一比对就把有长度约束的字符串列判成要放宽成 `max`、把 NOT NULL 列判成要去掉。**而 `allowDrop` 那条门管不到这里**（它只清 `Deleted`，不清 `Modified`）。`SyncTableAsync` 会把跳过的 ALTER 逐条记日志（静默跳过 = 被当成「同步成功了」）。
- **🔴 主键只发一条定义**：原先是「内联 `PRIMARY KEY`」+「表级 `CONSTRAINT PK_...`」两条并出（PG 直接 `multiple primary keys` 报错），现在只留**表级具名**那条 —— 具名的后续可定位可删。
- **可空列不显式输出 `NULL`**：`GenerateCreateTable`/`GenerateAddColumn` 只在 `!IsNullable` 时加 `NOT NULL`。省略即可空是两种方言的默认值。
- **不做（范围外）**：索引 / 唯一约束 / 外键的生成（`Diff` 只比列）；`SyncTableAsync` 第 1 步的 `EnsureCreatedAsync` 对**非空库是 no-op**（注释「创建数据库中不存在的表」是错的，真正建表的是后面 Diff 出的 `NewTables`），是个误导性的死步骤。

### Entity audit（`ICreatedAt` / `ICreatedBy` / `IUpdatedAt` / `IUpdatedBy`）

**创建 / 更新 的时间与人由框架自动盖章**，业务代码一行都不用写。与租户隔离同族：都是数据层的自动填充。

- **四个单字段能力接口，逐个 opt-in**（`Viv.Momo/Interface/`，与 `ITenant` / `ISoftDeleted` 同族的能力接口、**不是基类**，`EntityBase` 一字未动）：实体**有几个字段就实现几个接口**，没实现的一律不碰。**刻意不是一个大 `IAudited`** —— 不是所有实体都要完整四件套（纯日志表可能只要创建时间，关系表可能只要创建人）。
- **属性类型必须逐字是 `DateTime?` / `long?`**：C# 要求实现者与接口的属性类型**完全相同**，非空 `DateTime` 直接 **CS0738** 编译不过。可空是**有意的** —— 行可能是手工 SQL / 导入 / DB 默认值造出来的，那时 `null` 比 `0001-01-01` 容易发现得多。本次已把 16 个实体的 30 处 `DateTime` 统一成 `DateTime?`（改之前实测**业务代码零消费者**，所以是纯类型改动）。
- **填充挂在 `MomoDatabase`**（唯一入口，没新增机制）：`AutoSetInsertValue`（Id + TenantId + **四件套一起盖**，否则「只插不改」的行更新时间永远是空）/ `AutoSetUpdateValue`（**只**盖 `Updated*`）。判据是 `entity is ICreatedAt` 运行时判断 —— 泛型约束仍是 `where T : IEntity`，全仓四十来个实体只有一部分有四件套，收紧约束会让其余编译不过。两者都受 **`IsAutoSetValue`** 门控（该开关的语义就是「别碰我的值」）。
- **操作人取 `IVivContext.UserId`（人），不是 `SubjectId`（租户/组织/公司主体 —— `MomoDatabase.TenantId` 取的那个）**。`CurrentUserId` 是**属性**、调用时读，**不在构造时缓存** —— 与 `TenantId` 完全同一读法（构造时冻结会让 Wolverine 那条路整条读到 0）。无登录上下文（Worker / 消息消费 / 后台任务，`UserId == 0`）返回 **`null` 而不是 `0`**，否则审计列里混进一堆 0，跟真实存在的 `UserId = 0` 分不开。
- **🔴 `Update` 的创建信息保护（本次修的既有潜伏 bug）**：4 处 Update 走的都是 `Entry(existing).CurrentValues.SetValues(entity)`，而 `SetValues` 会把入参实体的**全部**映射列无差别覆盖到被跟踪实体上 —— 入参上 `CreatedAt`/`CreatedBy`/`TenantId` 通常是 `default`，于是**每次 Update 都把创建信息冲成 `NULL`、把行搬到租户 0 去**（后者更毒：全局查询过滤器会让行在业务侧直接「消失」）。审计字段真正开始写入之前它俩都是**潜伏**的（没人写过，冲掉了也看不出来）。修法是 **`CopyProtectedValues(existing, entity)` 在 `SetValues` 之前**把库里那份补回入参，之后连同盖章的 `Updated*` 一起 `SetValues`。
- **⚠️ 批量 Update（> `EFMaxCount`）走的是同一形状的另一个实现，必须单独挡**：`BuildUpdateSqlList` 反射**全部**公开属性拼 `UPDATE ... SET col = CASE Id WHEN ... END`，而且它**根本不加载库里的那一份** —— 没有可补的来源。所以那边改成按 **`IsProtectedColumn`** 直接**跳过**这几列（`ELSE {dbField} END` 自然保留原值）。判据只能问 `typeof(T)` 是否实现了该契约（没有实例可 `is`）。两个机制**共用同一份清单**，改一处要改两处。
- **`Worker` 侧没有触发点、也没有软删除的份**（明确范围外，不是遗忘）：
  - **EF `SaveChanges` 拦截器方案不可行** —— 批量 Insert（≥200）、批量 Update、**全部 `SoftDelete`** 都走 Dapper 原生 SQL，压根不经过 `SaveChanges`，覆盖不全。别走这条。
  - **软删除的 `DeletedAt` 是数据库端填的**（`SqlMagic.GetSoftDeleteSql` 用 `NOW()` / `GETDATE()`），绕开实体；`ISoftDeleted` 里也**没有 `DeletedBy`**。要补是独立改动。（**读侧过滤是另一回事，已经做了** —— 见 `### 读过滤器`；这里说的只是写侧盖章没有统一触发点。）
- **标记现状（`src/Vivian/Viv.Entity/Database/`，41 个实体）**：
  - **Apex 24 个 —— 按「实体现有字段」逐个标**：21 个完整四件套；`AtFileRecord` 只有 `CreatedAt` → 仅 `ICreatedAt`；`AtUserRoleRelation` 只有 `CreatedAt` + `CreatedBy` → 仅这两个（**这两个偏门实体正是「拆四个接口」而非一个大 `IAudited` 的理由**）；`AtUserBind` 一个审计字段都没有 → **不标**。
  - **Herta 16 个 `Et*` —— 原先一列都没有，本次整体新增四件套**（属性 + 接口）。它们都实现 `ITenant` / `ISoftDeleted`，是唯一会被 `CopyProtectedValues` 的租户保护照到的实体（Apex 一个都不实现 `ITenant`）。
  - **DeepRed 只有 `VtUser` 一个实体，同样没有审计列，本次未动。**
- **Herta 那 16 个实体「加了属性就等于加了列」**：EF 把公开属性全部映射成列，DB 里没有对应列时**每次读写都直接 `Invalid column name 'CreatedAt'`**（不是降级、不是忽略）。**Herta 的表还没建过**，跑一次 `initviv` 就能把 16 张 `Et*` 表连那 4 列一起建出来，不用手写 DDL。**Apex 才是真正的风险面**（23 个实体带审计列）：若它的表**已经建过**（建表时还没有这些字段），同步会走 `ADD COLUMN` 补上 —— 补列属于默认路径，不需要额外放宽 `allowAlterColumn`。反过来，**表已存在时改实体的列类型 / 可空性**属于 `Modified`，默认被拒。
- **⚠️ 测试覆盖的边界**：`AutoSetInsertValue` / `AutoSetUpdateValue` / `CopyProtectedValues` 是纯内存逻辑，有单测钉死（`Viv.Momo.Tests/AuditValueTests.cs`，探针 `MomoAuditSut` 在 `Viv.Fakes/Audit.cs`）。但**真正的落库路径（`SetValues` + `SaveChanges`）需要数据库，CI 没有** —— 那一段没有被自动化覆盖，别把这些单测当成端到端验证。

### Multi-tenancy

`VivContextMiddleware` reads `Viv_AppId`, `Viv_TenantId`, `Viv_UserId` from HTTP headers and hydrates `IVivContext` (scoped, backed by `AsyncLocal<long>`). **数据层租户隔离**（框架自动，业务代码无需手写租户条件）：

- **EF 全局查询过滤**：`EFAppContext.OnModelCreating` 遍历 `MomoDataFilters.All`，`TenantDataFilter` 对 `ITenant` 实体加 `HasQueryFilter`——`e => 过滤已关掉 || 无请求上下文 || e.TenantId == 当前租户`（同一次遍历里软删除那条也挂上，见 `### 读过滤器`）。覆盖全部 EF 谓词查询（`Exist`/`Count`/`SingleOrDefault`/`FirstOrDefault`/`FindList` 及 Async）和 `ExecuteDeleteAsync`。**表达式读的是 `EFAppContext` 实例属性**（`HasNoTenantContext` / `CurrentTenantId`），EF 每次查询用当前上下文重求值，跨请求正确 —— 详见 `### 读过滤器` 里那条「绝不能捕获外部对象当常量」，写成捕获常量的形状实测会被烘进缓存计划、租户值冻死在第一次查询上。
- **无上下文不过滤**：`tenantAccessor.Current == null`（后台消费者等无请求场景）时不过滤，避免静默破坏后台任务；HTTP 请求路径由 `VivContextMiddleware` 保证必有上下文，因此请求侧跨租户读取被拦截。
- **Dapper 单实体/删除**：`Find<T>/FindAsync<T>`（按 Id）、`Delete<T>/SoftDelete<T>`（谓词/Id/批量）在 `T : ITenant` 且当前有租户时追加 `AND [TenantId] = @TenantId`（`SqlMagic.AppendTenantFilter`，删改同样按租户隔离）。
- **逃生口（框架不自动加租户）**：接受原生 SQL 字符串的重载（`FirstOrDefault<T>(sql,…)`/`FindList<T>(sql,…)`/`FindScalar`/`Page`）由调用方自持 SQL，框架无法安全改写，跨租户风险由调用方负责。
- **Redis 租户库**：`TenantIdAllocator.AllocateDbIndex` 在**调用时**解析当前租户（`VivLocator.GetService<IVivContextAccessor>().Current?.SubjectId`），非构造时缓存，避免单例 allocator 被首个请求固化。
- **AsyncLocal 流进后台线程（约束）**：`VivContextAccessor` 的租户上下文存在静态 `AsyncLocal`，会随 ExecutionContext 流入 `Task.Run`/`new Thread`。请求中 fire-and-forget 的后台任务会**继承发起请求的租户**，请求结束后仍带着旧租户跑 → 后台跨租户（框架"无上下文不过滤"兜底此时不生效，因为继承的是非空租户）。业务代码如用 `Task.Run`/`new Thread` 做租户敏感操作，需自行 `ExecutionContext.SuppressFlow()` 或在任务内显式清除/重设租户上下文。

### Unified API response

Controllers return `VivApiResult` (implements `IActionResult`) — a `{ Code, Message, Data }` envelope. `Newtonsoft.Json` is used for serialization with `VivContractResolver` and **ISO 8601 + UTC** date format (`2026-11-12T08:00:00Z`, via `JsonNetSetting.ApplyDateTimeRule`). Model validation is suppressed via `SuppressModelStateInvalidFilter = true`; validation is handled by the `RequestFilterAttribute` pipeline instead.

**HTTP 状态码原样返回（白名单）**：`VivApiResult.ExecuteResultAsync` 默认强制 HTTP 200；如需原样返回非 200（301/302 重定向、304、404 等），业务在返回前先 `Response.StatusCode = xxx`（重定向再写 `Response.Headers["Location"]`）再返回 `VivApiResult`，`ExecuteResultAsync` 会按 `VivRunDefine.AllowedHttpStatusCodes`（`Viv.Engine.Abstractions`）白名单保留该状态码。白名单外状态码仍强制 200；直接用框架结果类型（`Redirect(...)`/`StatusCodeResult` 等）本就透传，不受此约束。中间件逃生口 `context.SetApiResponseAsync(code, httpStatus)` 同样按该白名单门控，白名单外状态码强制 200。

### Operation logging (Elysia)

- **触发（两条路径）**：① action 标 `[OperationLog(module, operation, params int[] codes)]`（`Viv.Elysia.Attributes`，**声明式 opt-in**，无需业务调 SetLog）② 业务代码 `ElysiaLogContextAccessor.SetLog(module, operation, description?, isRecord?)` 程序式声明。两条路径都需 `AddElysiaFilter()`（`ElysiaApiExtensions`，替换原来手动 `Filters.Add<RequestFilterAttribute>()`，同时注册 `RequestFilterAttribute` + `OperationLogFilterAttribute`）。
- **入口优先级（有 Current 优先）**：filter 入口先看 `ElysiaLogContextAccessor.Current`——已有值（外部已 Set/SetLog）**不覆盖**；为 null 才读 action 上的 `[OperationLog]` 特性播种（`Module/Operation` + `IsSet=true`）；无特性则预置空容器等业务 SetLog。`opCtx` 在 `await next()` 后被清空时兜底回退读特性。
- **AsyncLocal 预置容器（关键机制）**：AsyncLocal 只从父流向子，action 里 `SetLog` 的写入跨 `await` 流不回 filter 续段——`OperationLogFilterAttribute` 在 `await next()` 前先 `ElysiaLogContextAccessor.Set(new OperationLogContext())` 预置可变容器，`SetLog` 改的是容器**字段**（引用不变），filter 续段读同一引用即拿到结果。`OnActionExecutionAsync` **`finally` 一律 `Clear()`**（跳过发布 / 异常同样清），避免 keep-alive 或线程复用把 `Current` 带到下一请求，导致特性播种被跳过、串号或漏记。
- **`IsSet` 门控**：`OperationLogContext.IsSet` 区分「未声明记录意图」（无特性且业务没 SetLog → 跳过发布）与「明确不记录」（`isRecord:false`）——避免误发布未标注操作日志的请求。
- **状态码门控（仅特性播种时生效）**：result 为 `VivApiResult` 且业务信封码 `Code` 不在 `Codes` 内 → 不记录；`Codes` 默认 `[200]`（只记成功，`ApiResultCode.Success=200`）。
- **Description 缺省**：特性播种且业务没设 Description → 取 `result.Message`（特性注释：以返回结果的 Message 为日志内容）。
- **链路**：filter 发布 `UserOperationLogEvent`（`Viv.EventContracts/Apex/Logging`），`UserOperationLogConsumer`（`Viv.Apex.Worker/Consumers/Logging`）消费落库。
- **worker/非 filter 流程**：无预置容器时 `SetLog` 自建独立上下文（`IsSet=true`），不依赖 filter。

### CLI commands (Viv.Cli)

Create a command by implementing `AsyncCommand` and decorating it with `[VivCommand]`:

```csharp
[VivCommand("migrate", "执行数据库迁移")]
public class Cmd_Migrate : AsyncCommand
{
    public override Task<int> ExecuteAsync(CommandContext context) { ... }
}
```

- Drop into `Commands/` — auto-discovered at startup.
- Support aliases: `[VivCommand("clear, cl", "清除屏幕")]` → help displays `清除屏幕（别名: cl）`.
- Built-in commands: `clear` (aliased `cl`) always available.
- Interactive input via `InputMagic.GetInput()` / `.Confirm()` / `.Select()`; formatted output via `Out.Println()` / `.PrintlnError()` / `.PrintlnFormatJson()`.

**命令注入依赖（`CliTypeRegistrar` / `CliTypeResolver`）**：命令默认是 Spectre 自己的无参构造，什么都注入不了。要注入就把宿主容器的 `IServiceCollection` 传给 `VivCliHost`，StartAsync 之后 `UseContainer(provider)` 接上宿主 provider：

```csharp
var vivHost = new VivCliHost(new CliOptions { AppName = "..." }, builder.Services);  // 必须在 AddVivApp 之前
builder.AddVivApp();
var provider = await builder.StartAsync();
vivHost.UseContainer(provider);
```

- **命令类型由 `ScanCommands` 写进宿主注册表**（`AddTransient`），`CliTypeResolver` 从宿主 provider 解析 —— 这是命令注入得到 `IMomoDbContext` 这类服务的唯一来源。**Spectre 不替我们登记命令类型**，它经 registrar 登记的只有自己那两个组件（见下）。
- **一条命令一个作用域**：`VivCliHost.RunAsync` 在 `_app.RunAsync` 前后调 `CliTypeResolver.BeginScope` / `EndScope`。命令注入的 `IMomoDbContext` 是 Scoped，从根 provider 解析会拿到进程级那一份、永不释放，事务状态还会在命令之间串。
- **登记用 `AddTransient` 不是官方示例的 `AddSingleton`**：同一条作用域的理由 —— 单例命令会把第一次解析到的 Scoped 依赖一直攥着。
- **`VivCliHost` 必须在 `AddVivApp` 之前构造**：`ScanCommands` 是把命令类型写进宿主注册表的那一刻，容器一建好再登记就是无声失效。漏登的表现是命令看着一切正常、依赖全解析不出来，所以 `UseContainer` 会用 `IServiceProviderIsService`（只问「登记过没有」、不去实例化）验一次，缺了直接抛并点出是哪条命令、该在什么时候构造。`IServiceProviderIsService` 拿不到（非 MS DI 的 provider）就跳过这道检查，不做没有依据的判断。
- **🔴 `CliTypeRegistrar` 一律不写宿主的 `IServiceCollection`** —— 登记留在解析器自己那儿（`CliTypeResolver.Add`，一个 `Type → 工厂` 的表），`Resolve` 先查它、没有再落宿主作用域。**这不是洁癖，是必须**：`CommandApp.RunAsync` → `CommandExecutor.ExecuteAsync` **每跑一条命令**都要 `registrar.RegisterInstance(typeof(IConfiguration), ...)` 一次，而宿主注册表在 `StartAsync` 里 `Build()` 那一刻就被 MS DI 封成只读，照官方示例写宿主会**第一条命令就抛** `InvalidOperationException: The service collection cannot be modified because it is read-only.`，Spectre 把它渲染成一行 `Error: ...` 打在 REPL 里。另一处 `Register(typeof(DefaultPairDeconstructor))` 发生在 `CommandApp` 的**构造函数**里，所以 `CommandApp` 必须早于容器建好（即 `VivCliHost` 早于 `AddVivApp`）—— 那一条走的是 `ActivatorUtilities.CreateInstance`，不依赖 Autofac。
  顺带纠一条：**`IServiceCollection.IsReadOnly` 在真宿主上确实是 true**（实测 `AutofacServiceProviderFactory` + `HostApplicationBuilder.Build()` 这条路会封），只有 `new ServiceCollection().BuildServiceProvider()` 不封 —— 早先拿后者做探针得出过「这护栏不触发」的结论，是错的。
- **Spectre 的 `ITypeRegistrar` 官方示例其余部分也不能照搬**：它 `Build()` 里自己 `BuildServiceProvider()`、`Dispose()` 里自己拆，而 Spectre **每条命令跑一次 `RunAsync`、每次都调一次 `Build()` 并释放返回的解析器** —— 照搬会在 REPL 里每敲一条命令建拆一个容器，宿主容器第一条命令下去就没了（`VivLocator` 指着的就是那个）。所以这里 `Build()` 返回的是**复用宿主的解析器**，`Dispose()` 只收自己那层作用域。
- `Viv.Cli` 只依赖 `Microsoft.Extensions.DependencyInjection.Abstractions`，**不认识 Autofac**；`AutofacServiceProviderFactory` 由宿主（`VivAppBuilder` / `AddVivApi`）提供。
