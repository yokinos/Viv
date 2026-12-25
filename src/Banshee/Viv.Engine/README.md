# Viv.Engine 家族

装配中心与运行时层，按职责拆成四个工程：`Viv.Engine`（组合根、配置、运行时、Worker/桌面宿主）、
`Viv.Engine.Abstractions`（响应信封、选项模型、失败判定）、`Viv.Engine.Http`（Hosting 与 Gateway 共享的 HTTP 层：中间件、CORS、JWT 验签、转发头、请求令牌、限流配置模型、Aspire 服务发现）、`Viv.Engine.Hosting`（API 宿主与 HTTP 管道、SSE、限流规则声明）、
`Viv.Engine.Gateway`（YARP 网关与分布式限流）。业务宿主只调各工程的 starter，不自己拼这些基础设施。

**目录**：[定位与边界](#1-定位与边界) · [工程与代码结构](#2-工程与代码结构) · [配置加载](#3-配置加载) ·
[装配 AddViv](#4-装配-addviv) · [宿主启动](#5-宿主启动) · [请求管道与上下文](#6-请求管道与上下文) ·
[响应与错误](#7-响应与错误) · [本地事件总线](#8-本地事件总线) · [工作单元与分布式锁](#9-工作单元与分布式锁) ·
[SSE 与限流](#10-sse-与限流) · [健康检查与指标](#11-健康检查与指标) · [配置项](#12-配置项) ·
[常见坑](#13-常见坑) · [测试](#14-测试)

---

## 1. 定位与边界

**做**：配置绑定与静态快照、模块门控与 DI 装配、API / Worker / Gateway / 桌面四种宿主启动、
上下文头与内部签名校验、本地事件总线、工作单元与分布式锁的拦截、响应信封与异常映射、
SSE、网关路由与限流、健康检查注册、指标读取、异步任务查询端点。

**不做**：

| 不做的事 | 归属 |
|---|---|
| 具体数据库 / MQ / 缓存 / 长连接实现 | `Viv.Momo`（+ 方言子模块）/ `Viv.Nana`（+ 传输子模块）/ `Viv.Redis` / `Viv.Kinna` |
| 业务鉴权策略 | 只注册 JwtBearer，控制器是否 `[Authorize]` 归业务 |
| Aspire 宿主集成 | `AddServiceDefaults()` / `MapDefaultEndpoints()` 由宿主调，框架不引 Aspire |
| Gateway 的路由 JSON | `VivGatewayRouteBuilder` 从 Aspire 服务发现生成，零手写 |
| gRPC / MagicOnion 服务端本身 | `Viv.Keke.Grpc` / `Viv.Keke.MagicOnion`（Engine 只按 `KekeOption` 接线） |

完整传输链路文档见 [`docs/`](../../../docs/README.md)：`http-flow.md`、`ws-flow.md`、`sse-flow.md`、`rpc-flow.md`、`mq-flow.md`。

---

## 2. 工程与代码结构

| 工程 | 放什么 | 关键引用 |
|---|---|---|
| `Viv.Engine`（39 文件） | 组合根与运行时：`AddViv` / `VivConfigLoader` / `VivModules` / `VivRegister`、Worker 与桌面宿主、本地事件、工作单元、锁、指标、健康检查、后台初始化 | 全部能力模块 + `Viv.Engine.Abstractions` + Autofac |
| `Viv.Engine.Abstractions`（10 文件） | 响应信封 `VivApiResult(.T)`、`ApiResultCode`、`VivRunDefine`、`FailDetector`、`EnvOptions`、`JsonNetSetting`、JSON 转换器（`Json/`） | `Viv.Contracts`、`Viv.Delusion`、Newtonsoft.Json、AspNetCore 共享框架 |
| `Viv.Engine.Hosting`（21 文件） | API 宿主 `AddVivApi` / `RunVivApi`、过滤器、SSE、`[VivRateLimit]` 特性与清单构建、OpenAPI 转换器、Scalar、异步任务端点 | `Viv.Engine.Http`、`Viv.Engine`、`Viv.Keke(.Grpc/.MagicOnion)`、`Viv.Skirk`、AspNetCore 共享框架 |
| `Viv.Engine.Http`（11 文件） | Hosting 与 Gateway 共享：`RequestTrackMiddleware`、`ApiStartedMiddleware`、`RequestTokenResolver`、`VivForwardedHeaders`、`IVivContextProvider` / `DefaultVivContextProvider`、`VivCors`、`VivJwtBearerHelper`、`AspireServiceDiscovery`、`VivRateLimitOptions` / `VivRateLimitManifest` | `Viv.Engine`、`Viv.Engine.Abstractions`、`Viv.Contracts`、AspNetCore 共享框架 |
| `Viv.Engine.Gateway`（14 文件） | 网关宿主 `AddVivGateway` / `RunVivGateway`、`VivGatewayRouteBuilder` / `IGatewayRouteProvider`、分布式限流（中间件、计数、规则集、规则发现、白名单、放行判定）、连接亲和负载均衡 | `Viv.Engine.Http`、`Viv.Engine`、`Viv.Engine.Abstractions`、`Viv.Redis`、Yarp.ReverseProxy |

```
Viv.Engine/（组合根 + 运行时）
├── VivEngine.cs              全局入口：VivOptions 静态快照、VivAppStartTime、CurrentSnapshot
├── VivConfigLoader.cs        唯一配置绑定入口（Load / AddVivConfig / AddVivConfigFromConfiguration）
├── VivModules.cs             模块描述符清单（VivModule record；顺序即装配顺序）+ 装配摘要
├── VivRegister.cs            各子系统注册（RegisterNana / RegisterDatabase / RegisterOutbox / RegisterKeke …）
├── VivEngineExtensions.cs    AddViv、VivAutofacRegister、DIOptions 扫描注册、代理挂载、HttpContext 快捷扩展
├── VivStartWorkerExtensions.cs   Worker 宿主：AddVivWorker / RunVivWorker
├── VivAppBuilder.cs          第四种宿主：控制台 / WinForms / WPF
├── Power/InternalTrustGuard.cs  启动期内部信任配置守卫
├── ProxyPolicy.cs            接口代理 / 类代理分流判定
├── DependencySelfCheck.cs    启动自检：像服务/仓储却没注册的类
├── LocalEvents/              本地总线：LocalEventBus、处理器分发器、Scope、AttemptListener
├── UnitOfWork/               工作单元：ITransactionKernel、MomoTransactionAdapter、UnitOfWorkManager、拦截器与注册期校验
├── Locking/                  分布式锁拦截器、DistributedLockAccessor、LockKeyTemplate、注册期校验
├── Metrics/VivMeter.cs       IVivMeter 实现：MeterListener 收账
├── HealthChecks/             DatabaseHealthCheck、RedisHealthCheck、MqttHealthCheck
├── HostedServices/           RedisPreheatHostedService、VivSagaTableInitializer
├── Logging/LoggingBuilderExtensions.cs
└── Options/                  VivOptions、VivCacheOptions、CorsOptions

Viv.Engine.Abstractions/（信封与配置模型）
├── VivApiResult.cs / VivApiResult.T.cs / ApiResultCode.cs
├── VivRunDefine.cs           （头名只是 Viv.Contracts.VivHeaderContract 的别名）
├── FailDetector.cs           统一成败判定
├── EnvOptions.cs             环境、服务名、内部签名、信任代理、HTTPS 跳转等
├── JsonNetSetting.cs         时间格式与序列化统一规则
└── Json/                     VivContractResolver、JsonConverterLong、NullToEmptyStringValueProvider

Viv.Engine.Hosting/（API 宿主 + HTTP 管道）
├── VivStartApiExtensions.cs  AddVivApi / RunVivApi
├── VivAsyncTaskApiExtensions.cs  MapVivAsyncTasks（只读 / 取消端点）
├── WebApiExtensions.cs       Scalar 挂载（VivUseScalar）
├── Middleware/               VivContextMiddleware
├── Filter/                   VivExceptionFilterAttribute、VivApiResultFilterAttribute
├── LocalEvents/              LocalEventFlushFilterAttribute、LocalEventFlushMiddleware
├── Power/                    HotUpdateService
├── RateLimit/                VivRateLimitAttribute、VivRateLimitManifestBuilder（声明侧）
├── Sse/                      VivSseExtensions / Session / Writer / Frame / Events / Options
└── OpenApi/                  VivOpenApiOperationTransformer、VivOpenApiSchemaTransformer、VivOpenApiXmlDocHelper

Viv.Engine.Http/（Hosting 与 Gateway 共享的 HTTP 层）
├── VivJwtBearerHelper.cs     JwtBearer 注册判定与配置（RS256 公钥验签）
├── VivCors.cs                CORS 策略
├── AspireServiceDiscovery.cs Aspire 服务发现读取
├── IVivContextProvider.cs / DefaultVivContextProvider.cs
├── Middleware/               RequestTrackMiddleware、ApiStartedMiddleware
├── Power/                    RequestTokenResolver、VivForwardedHeaders
├── RateLimit/                VivRateLimitManifest（清单模型与 JSON 口径）
├── Options/VivRateLimitOptions.cs
└── Web/                      app.css、app.js、notfound.html、welcome.html（中间件渲染用，复制到输出）


Viv.Engine.Gateway/（网关宿主）
├── VivStartGatewayExtensions.cs  AddVivGateway / RunVivGateway
├── VivGatewayRouteBuilder.cs / IGatewayRouteProvider.cs
├── LoadBalancing/KinnaUserAffinityLoadBalancingPolicy.cs
├── RateLimit/                DistributedRateLimitMiddleware、RateLimitRuleSet(.Provider)、RuleDiscoveryService、
│                             RedisRateLimitCounter、RateLimitWhitelist、IVivRateLimitGate、IVivRateLimitDimensionProvider
└── Options/VivGatewayOptions.cs
```

| 类型 | 职责 | 生命周期 |
|---|---|---|
| `VivConfigLoader` | 绑定 `VivOptions`、写全局快照、注册配置到 DI | 静态 |
| `VivEngine` | 持有 `VivOptions` 静态快照与启动时间 | 静态 |
| `VivRegister` / `VivModules` | 按模块清单把各子系统装进 DI，输出启用/跳过摘要 | 启动期 |
| `VivEngineExtensions` | `AddViv`、Autofac 扫描注册、UoW/锁代理挂载、启动自检 | 启动期 |
| `RequestTrackMiddleware`（Hosting） | traceId 生成/复用、holderId 验签采纳、`finally Clear` | 中间件（瞬态） |
| `VivContextMiddleware`（Hosting） | 每请求水合 `IVivContext` 快照，结束 `Clear` | 中间件 |
| `IVivLocalEventBus` → `LocalEventBus` | 本地事件内存队列与分发 | Scoped |
| `IVivLocalEventScope` → `LocalEventScope` | 非请求管道场景包一层自动 Flush/Discard | Scoped |
| `IVivUnitOfWork` → `UnitOfWorkManager` | 嵌套合并的事务入口 | Scoped |
| `ITransactionKernel` → `MomoTransactionAdapter` | 把事务底层接到 `IMomoDbContext` | Scoped（与 `IMomoDbContext` 同实例） |
| `IDistributedLock` → `DistributedLockAccessor` | 分布式锁门面（走 Redis） | Singleton |
| `IVivMeter` → `VivMeter` | `Viv.*` 指标读数 / 重置 | Singleton |

---

## 3. 配置加载

`VivConfigLoader` 是全进程唯一的 `VivOptions` 绑定入口（`VivOptions` 段 + `VivOptions__*` 环境变量覆盖）：

- `Load(IConfiguration)`：`GetSection("VivOptions").Get<VivOptions>()`，写入 `VivEngine.VivOptions` 与启动时间并返回；节点缺失返回默认实例。**有副作用**，测试取配置也走它。
- `AddVivConfig(builder)`（推荐）：静态实例模式，`Load` 后把非 null 配置注册为 `T` + `IOptions<T>` 单例；可注入 `T` 或 `IOptions<T>`。某模块节点为 null 时**不注册**该类型。
- `AddVivConfigFromConfiguration(builder)`：动态模式，`Configure` + `IOptionsMonitor`，支持热更新；只能注入 `IOptionsMonitor<T>` / `IOptionsSnapshot<T>` / `IOptions<T>`，**不能注入 `T`**。静态快照仍是启动时冻结的，走静态读取的几处（`RequestTokenResolver`、网关判定、`ApiStartedMiddleware`）看不到刷新。两种模式互斥。

模块配置段的名与路径都来自 `VivModules.All`（不走散落的 if）；嵌套子配置单独注册：`CacheOption:RedisOptions`、`TickOption:TickerQ`、`KekeOption:GrpcOption`；`VivInternalTokenOptions` 从 `EnvOption.InternalToken/ServiceName` 派生。

配置类型有各自的归属工程：`VivCacheOptions` / `CorsOptions` / `VivOptions` 在 `Viv.Engine.Options`；
`TokenOptions` / `S3Options` / `VivInternalTokenOptions` 在 `Viv.Contracts.Abstractions.Options`；
`AiModelProfile` / `IAiClientFactory` 是**刻意的命名空间例外**：命名空间沿用 `Viv.Contracts.Abstractions.Options` / `Viv.Contracts.Abstractions`，文件却放在 `Viv.Sandrone/Ai/` —— 因为 `IAiClientFactory` 的签名用到 MEAI 的 `IChatClient`，留在 Sandrone 才能让 `Viv.Contracts.Abstractions` 保持零包依赖（不为 MEAI 加包）。看到命名空间与工程不一致不要搬回去；
`NanaOptions` 在 `Viv.Nana.Options`；`MqttOptions` 在 `Viv.Nana.Mqtt`；`KinnaModuleOptions` 在 `Viv.Kinna.Options`；
`SkirkOption` 在 `Viv.Skirk.AsyncTask.Options`；`OutboxOptions` / `InboxOptions` 在各自 Skirk 子工程。

---

## 4. 装配 AddViv

`AddViv(services, vivOptions)` = `InternalTrustGuard.Validate(vivOptions)` + `VivRegister.Register` → `VivModules.RegisterAll`。

`VivModules.All` 是模块清单（`VivModule(Name, OptionsType, Section, OptionsOf, IsOn, Register)`），**顺序即装配顺序**
（Log 最前；Nana 的 Saga DbContext 必须先于 `UseWolverine`）。`OptionsOf` 与 `IsOn` 分开：配置存在但 `IsEnabled=false`
时配置对象仍注册、模块不装，摘要里分别标 `未配置` / `IsEnabled=false`；Token 额外标出实际装的是 `Token(jwt)` 还是 `Token(none)`。

| 模块 | 配置段 | 开关语义 | 装配 |
|---|---|---|---|
| Log | `LogOption` | `IsEnabled` | Serilog 或 no-op logger |
| IdGenerator | — | 恒装 | 按 `EnvOption.MachineId` 建 `DefaultIdGenerator`，`IdMagic.SetDefault` |
| Keke | `KekeOption` | `IsEnabled` | HTTP 客户端、gRPC 拦截器/服务端、MagicOnion 服务端 |
| Cache | `CacheOption` | `IsEnabled` | Redis / Garnet 连接与缓存服务 |
| Nana | `NanaOption` | `IsEnabled` | Wolverine + 选中的 MQ 传输 + Saga + 事件发布器 |
| Mqtt | `MqttOption` | `IsEnabled` | `IMqttClientService` + 托管连接 |
| Database | `DatabaseOption` | `IsEnabled` | Momo 上下文、DIOptions 数据访问服务、UoW 内核适配器 |
| HealthChecks | — | 恒装 | 按启用模块挂 `redis` / `database` / `mqtt` / `rabbitmq` 或 `pulsar` |
| Outbox | `OutboxOption` | `IsEnabled` | 发件箱与投递器（要求 Database；投递器还要求 Nana） |
| Inbox | `InboxOption` | 启用 Database 且未显式关闭 | 幂等表与清理器 |
| Skirk | `SkirkOption` | `IsEnabled` | 异步任务（要求 Database） |
| Kinna | `KinnaOption` | `IsEnabled` | 长连接、Hub 配置、准入与推送 |
| Token | `TokenOption` | 恒装 | `JwtTokenService` 或 `NoneTokenService`（看 `VivJwtBearerHelper.CanRegister`） |
| Scheduler | `TickOption` | `IsEnabled` | TickerQ |
| S3 | `S3Option` | `IsEnabled` | `VivS3Service` |
| LocalEvent | — | 恒装 | 扫描 `IVivLocalEventHandler<>` 与本地总线 |
| OtherServices | — | 恒装 | `IAiClientFactory` 等通用实现 |

`RegisterAll` 开头先注册常驻项：`IVivMeter`（`VivMeter`）、`IVivContextAccessor`（`VivContextAccessor`）、`IVivContext`（`VivContext`）。

「配了就能注入、装不装看开关」是两件事：`IsEnabled = false` 时模块不装，但它的配置对象仍按 `AddVivConfig` 规则注册。

### Autofac 装配（`VivAutofacRegister` / `VivEngineExtensions`）

1. `TimeProvider.System` 单例。
2. `AutoDependencyRegister`：扫 `IVivDependency` 实现与 `[VivDependency]`，默认 Scoped，可指定 Lifetime / AsSelf / Tag（keyed）；不指定 AsSelf 时按除 `IVivDependency` 外的接口注册，无接口则 AsSelf。
3. 宿主自定义 `customSet`。
4. `DIOptions` 扫描（`FilterTypeOptions` 并集）：Service / Repository 实现按类型注册 Scoped。
5. **启动自检** `DependencySelfCheck`：类名以 `Service` / `Repository` 结尾、未实现 `IVivDependency` 且不在 `DIOptions` 扫描结果里的类直接抛（排除 `*.Tests` 与 `Viv.Fakes`）。
6. **代理注册**（`RegisterScannedTypes`）：只有标了 `[VivUnitOfWork]` 或 `[VivDistributedLock]` 的类型才挂 Castle 代理，其余零开销。
   - 有业务接口 → 接口代理（`AsImplementedInterfaces` + `EnableInterfaceInterceptors`）；无接口 → 类代理（`AsSelf` + `EnableClassInterceptors`，要求 public、非 sealed、被拦方法 public virtual）；
   - 两种特性同时命中时顺序 = **锁外层、事务内层**（先拿锁再开事务，提交后才释放锁）；
   - 开放泛型不挂代理（标了特性在启动期直接抛）。
7. 工作单元与分布式锁的启动期校验（见 §9）。

---

## 5. 宿主启动

| 宿主 | 注册 | 启动 | 工程 | 场景 |
|---|---|---|---|---|
| API | `AddVivApi(configureMvc?, serviceCollectionConfigure?)` | `RunVivApi(configure?)` | `Viv.Engine.Hosting` | HTTP / SSE / gRPC / MagicOnion / Hub |
| Worker | `AddVivWorker()` | `RunVivWorker()` | `Viv.Engine` | 后台消费、定时任务 |
| Gateway | `AddVivGateway(configFile?, rateLimitFile?, …)` | `RunVivGateway(configure?, configureReverseProxy?)` | `Viv.Engine.Gateway` | YARP 反向代理 |
| 桌面 / 控制台 | `VivAppBuilder.Create(args)` → `AddVivApp()` | `StartAsync()` / `StopAsync()` | `Viv.Engine` | WinForms / WPF / CLI |

### 5.1 API（`Viv.Engine.Hosting`）

- `AddVivApi`：`AddVivConfig()` → Autofac 根容器（`VivAutofacRegister`）→ Serilog 挂载 → `AddViv` → 注册 `IVivContextProvider`（`DefaultVivContextProvider`）→ 按 `KekeOption.GrpcOption.Protocol` 配 Kestrel 与 gRPC/MagicOnion 服务端 → JwtBearer（`TokenOption` 可注册时；匿名服务跳过）→ 宿主自定义注册 `serviceCollectionConfigure` → MVC（`VivExceptionFilterAttribute`、`VivApiResultFilterAttribute`、`LocalEventFlushFilterAttribute`、Newtonsoft 驼峰 + 时间规则）→ OpenAPI（转换器 + 文档服务器短名）→ CORS（只按宿主环境判断，不读 `EnvOption.Env`）。
- `RunVivApi` 管道顺序：
  `UseForwardedHeaders` →（开发环境）`MapOpenApi` / `VivUseScalar` → `RequestTrackMiddleware` → `ApiStartedMiddleware` → `UseStaticFiles` → `UseRouting` → `UseCors` →（`hasAuth`）`UseAuthentication` → `VivContextMiddleware` → `LocalEventFlushMiddleware` →（`EnableHttpsRedirection`）`UseHttpsRedirection` →（`hasAuth`）`UseAuthorization` → `MapControllers` → `GET /_viv/ratelimits`（`[VivRateLimit]` 规则清单，框架自动映射）→ gRPC / MagicOnion 映射 → `configure?`（`MapDefaultEndpoints`、`UseTickerQ`、`MapHub`…）。
- 没有 `TokenOption` 的匿名服务**不调用** `UseAuthentication/UseAuthorization`（否则首请求解析 `IAuthenticationSchemeProvider` 失败）；`AddVivApi` 与 `RunVivApi` 共用 `VivJwtBearerHelper.CanRegister` 判定。
- 默认 `EnableHttpsRedirection = false`：TLS 在网关/边缘终止，下游自跳会把浏览器甩出网关并丢掉 `/{短名}` 前缀。

### 5.2 Gateway（`Viv.Engine.Gateway`）

- 管道：`UseForwardedHeaders` → `RequestTrackMiddleware`（traceId/holderId 信任根）→ `ApiStartedMiddleware` → `UseWebSockets`（KeepAlive 默认 15 秒）→（开发环境）私有网络 CORS 预检 → `UseCors` → `DistributedRateLimitMiddleware`（PreAuth：只跑 ip/global 规则）→ `UseAuthentication`（只解析不强制；`/ws/**` 允许 `access_token`）→ `UseAuthorization` → `DistributedRateLimitMiddleware`（PostAuth：跑 user/appId/tenant 规则，取 claims）→ `UseOutputCache` → **上下文头注入中间件**（剥离客户端伪造头/敏感 query → 按 claims 回填 → HMAC 签名 `x-request-token`）→ `MapReverseProxy`（SessionAffinity / LoadBalancing / 健康检查）→ `configure?`。
- 路由由 `VivGatewayRouteBuilder.Build()` 从 Aspire `services__*` 生成，每个服务 5 类路由（`/{short}/api/**`、`/docs/{short}/scalar|openapi/**`、`/ws/{short}/**`）；短名优先读 `VivGateway:ShortNames`，否则按服务名推断（`viv-herta-link` → `hertalink`）。
- YARP cluster 统一 `AllowResponseBuffering = false`、`ActivityTimeout` 默认 30 分钟（`VivGateway:StreamActivityTimeoutSeconds`）。
- 限流配置来自 `viv.ratelimit.json` 的 `CustomRateLimit` 节（`VivRateLimitOptions`，定义在 `Viv.Engine.Http`）：`DefaultRule` 是默认规则，`Rules` 是按服务短名 / 下游路径 / 方法匹配的具名规则；规则模型与匹配见 `RateLimit/RateLimitRuleSet.cs`。
- **子服务声明限流**：`[VivRateLimit]`（Hosting 的 `RateLimit/VivRateLimitAttribute.cs`）贴 Controller/Action，`Name` 可省略（自动 `{controller}-{action}-{序号}`）；`RunVivApi` 启动时扫描 Controller 端点生成清单并自动映射 `GET /_viv/ratelimits`（`VivRateLimitManifestBuilder.cs` 在 Hosting，清单模型 `VivRateLimitManifest` 在 Http，路径取端点模板、方法取动作自身），同时做启动校验（仅 `/api` 路由、`Window > 0`、`QueueLimit >= 0`、`Methods` 无空值、规则名合法且唯一，违反直接抛）。网关 `RateLimitRuleDiscoveryService` 按 `VivGateway:RateLimitDiscoveryIntervalSeconds` 轮询各集群目标，按短名盖章（`Name = {短名}-{Name}`、`Service = 短名`）后交 `RateLimitRuleSetProvider.UpdateDiscovered` 与本地规则合并（本地同名优先；失败沿用上次、超过 `RateLimitDiscoveryStaleSeconds` 才丢弃）。
- 启动时打印每个集群目标数（`LogClusterDestinations`），低于预期通常意味着服务发现把多端点按服务名合并了。

### 5.3 Worker 与桌面宿主（`Viv.Engine`）

- `AddVivWorker` 只做配置、Autofac、`AddViv`、日志与编码注册；`RunVivWorker` = Build → `VivLocator.Initialize` → `host.Run()`。
- `VivAppBuilder`：`Create(args)` 以 `ContentRootPath = AppContext.BaseDirectory` 建 `HostApplicationBuilder`（快捷方式启动时 cwd 随机）；`AddVivApp()` 只做配置绑定、Autofac 容器、`AddViv`、日志与编码注册（不装 HTTP 管道/MVC/JWT）；`StartAsync()` = Build + `VivLocator.Initialize` + `IHost.StartAsync`，之后 `Provider` 可取（Scoped 服务需自己 `CreateScope()`）。提供 `Services`、`Configuration`、`ConfigureContainer`（Autofac 额外登记，Build 后调用直接抛）、`SetVivContext` / `ClearVivContext`（写 Singleton 的 `IVivContextAccessor`，桌面登录流程用）。一个进程只允许 `StartAsync` 一次（`VivLocator.Initialize` 不可重复）。

---

## 6. 请求管道与上下文

`Viv.Engine.Http` 内的中间件与解析器（`VivContextMiddleware` 在 `Viv.Engine.Hosting`）：

- `RequestTrackMiddleware`：网关 `traceId` 取当前 OTel span 的 `TraceId`（32 位小写 hex，无监听者时随机生成同格式）并写请求/响应头；非网关复用上游 `x-trace-id`，没有则同样取当前 span 的 `TraceId`。holderId 网关恒 `GenerateHolderId()`；非网关 `RequestTokenResolver.TryGetTrustedHolderId` 验签通过才采用上游值，否则自生。`finally` 清 `VivCallContext`。
- `VivContextMiddleware`：每请求开头按 `IVivContextProvider` 取 `VivContextContent`，拿不到返回 `ApiResultCode.TokenEmpty` 短路；`finally` 恒 `IVivContext.Clear()`。`DefaultVivContextProvider`：先 `RequestTokenResolver.GetContextFromHeaders`（验签通过；要求 AppId>0、UserId>0），再回落 JWT claims。`ShouldSkip`：无 endpoint（含 gRPC）、`[AllowAnonymous]`、无 `IHttpMethodMetadata`、非 `/api` 路径 → 跳到 legacy body 分支。
- `RequestTokenResolver`（`Power/`）：`SignContextHeaders` / `VerifySignature` / `GetContextFromHeaders` / `GetContextFromTokenAsync` / `TryGetTrustedHolderId`；密钥只取 `EnvOption.InternalToken`。
- `InternalTrustGuard`（`Viv.Engine/Power/`）：启动期要求生产/预发/测试、带库、网关宿主必须配 `InternalToken`；开发逃生需 `EnvOption.Env` 与宿主环境同时为 Development。
- `ApiStartedMiddleware`：`/` 返回欢迎页（网关为 `gateway.html`）或 404 页；404 且是 `/api` Ajax 请求则改写为 `VivApiResult(NotFound)`（HTTP 200）。
- 头名常量在 `Viv.Contracts.VivHeaderContract`（`Viv.Contracts` 工程根），`Viv.Engine.Abstractions` 的 `VivRunDefine` 只是别名。逐跳细节见 [http-flow.md](../../../docs/http-flow.md)。

---

## 7. 响应与错误

- `VivApiResult`（`Viv.Engine.Abstractions` 工程，命名空间 `Viv.Engine.Abstractions`）：`IActionResult` 实现，含 `TraceId`（取 `HttpContext.TraceIdentifier`）、`Code`、`Message`、`Data`；`ExecuteResultAsync` 写 JSON、按 `VivRunDefine.AllowedHttpStatusCodes` 白名单保留原状态码，其余强制 200；结果写入 `HttpContext.Items[VivRunDefine.ApiResultItemKey]`。泛型 `VivApiResult<T>` 提供强类型 `Data`。
- `ApiResultCode` 区间：`2xx` 成功（`Success=200`、`Accepted=201`）；`-2xx` 参数与通用业务（`Error=-200` 业务统一兜底、`RequestLimit` 等）；`-4xx` 登录/Token/签名；`-6xx` 权限；`-7xx` 不存在；`-5xx` 底层/中间件/第三方故障。
- `FailDetector.IsFailed`（`Viv.Engine.Abstractions`）：`VivApiResult` 看 `Code` 是否落在 2xx；`IBooleanResult` 取反 `IsSuccess`；其余返回视为成功。工作单元与本地事件共用这一份判定。
- MVC 过滤器（`Viv.Engine.Hosting/Filter/`）：`VivExceptionFilterAttribute`（异常 → 错误信封；`VivBusinessException` 带 Output、`DistributedLockException` → `BusyError`、`VivConnectionException` 按外层码映射）、`VivApiResultFilterAttribute`（占位）、`LocalEventFlushFilterAttribute`。
- 非 MVC 场景可用 `HttpContext.SetApiResponseAsync(code, httpStatus?)`（`VivEngineExtensions` 里的扩展，同受白名单约束）。
- `VivAsyncTaskApiExtensions.MapVivAsyncTasks()`（Hosting）挂 `POST /api/VivAsyncTasks/{get,query,cancel}`（只读与取消，归属以 `IVivContext` 为准）。
- JSON 序列化统一由 `JsonNetSetting` / `Json/`（`Viv.Engine.Abstractions`）负责；`VivContractResolver` 等已不再在 Sandrone。

---

## 8. 本地事件总线

本地事件 `LocalEvent`（`Viv.Contracts.Abstractions.Events`）是进程内同作用域的同步事件，与 Nana 的跨进程事件 / 本地队列互不引用。实现位于 `Viv.Engine/LocalEvents`（目录名是复数 `LocalEvents`：若叫 `LocalEvent` 会遮蔽类型名 CS0118）。

- 契约（`Viv.Contracts.Abstractions`）：`LocalEvent`、`IVivLocalEventHandler<TEvent>`、`LocalEventHandler<TEvent>`、`IVivLocalEventBus`（`PublishAsync` / `FlushAsync` / `Discard` / `Mark` / `RewindTo`）、`IVivLocalEventScope`。
- 实现 `LocalEventBus`（Scoped）：FIFO 队列，状态 `Pending → Draining → Done`；`FlushAsync` 最多 5 轮（处理器内可再入队，轮数上限防递归死循环），处理器按注册顺序串行 `await`，异常直接上抛；`Discard` 清队进终态；`Dispose` 发现未 Flush 只记 Warning。
- `LocalEventRegistration`：扫 `IVivLocalEventHandler<>` 实现（无需特性/`IDependency`），按闭合事件类型注册分发器 `LocalEventHandlerInvoker<TEvent>`；扫到 0 个处理器不报错。
- 触发点（Hosting 的 `LocalEvents/`）：`LocalEventFlushFilterAttribute`（HTTP/MVC，结合 `FailDetector` 判成败）、`LocalEventFlushMiddleware`（非 MVC 端点，位于 `VivContextMiddleware` 之内）、`VivConsumer` / `VivLocalConsumer` 的 `finally`；代码里手写后台任务用 `IVivLocalEventScope.RunAsync`。
- `LocalEventAttemptListener`（`ITransactionAttemptListener`）：每次事务尝试前 `Mark()`，失败时 `RewindTo(mark)`，避免 EF 自动重试把失败尝试入队的事件随成功那次一起发出去。

---

## 9. 工作单元与分布式锁

契约在 `Viv.Contracts.Abstractions`（`IVivUnitOfWork`、`IDistributedLock`）与 `Viv.Contracts.Attributes`（`[VivUnitOfWork]`、`[VivDistributedLock]`）；实现与代理都在 `Viv.Engine` 的 `UnitOfWork/` 与 `Locking/`。

### 工作单元

- `UnitOfWorkManager`（Scoped）：`ExecuteAsync(work, commitWhen?)`；嵌套合并（`_depth`，内层直接并入外层，不单独提交/重试）；异常回滚后原样上抛；`commitWhen` 决定成功是否提交（消费侧传 `result.IsSuccess`）。
- `MomoTransactionAdapter`（`ITransactionKernel`，Scoped，与 `IMomoDbContext` 同实例）：把 `ExecuteInTransactionAsync` 委托给 Momo，后者负责重试策略、跟踪器快照还原、提交观察者。
- 拦截器路径：`VivUnitOfWorkInterceptor` + `UnitOfWorkInterceptorAdapter`（`AsyncDeterminationInterceptor` 适配 `IAsyncInterceptor`，必须独立注册类型）。支持 `Task` / `Task<T>`；同步方法与 `ValueTask` 一律在注册期报错。
- 启动期校验（`UnitOfWorkRegistration.Resolve`）硬拦截：开放泛型、非 public / static 方法、属性访问器、被拦类型非 public/sealed/无 public 构造/方法非 virtual（类代理）、实现方法不是接口成员（接口代理）、没标在接口上、标了特性却没配 `DatabaseOption`。接口代理下的自调用（`this.Xxx()`）拦不到，靠把特性标在最外层公开方法规避。

### 分布式锁

- `[VivDistributedLock("order", KeyTemplate = "{tenantId}:{orderId}")]`：模板占位符三种来源 —— 参数名、参数属性路径（`{request.OrderId}`）、上下文 token（`tenantId` / `userId` / `appId`）；也支持参数实现 `ILockKey`、或 `Global = true`（三种必须恰好一种，空 key 或错模板启动期/运行期硬报错）。模板即完整业务 key（`LockKeyTemplate`），运行期解析为空抛 `DistributedLockKeyException`。
- `DistributedLockAccessor`（`IDistributedLock`）：把 key 经 `LockKeyMagic.Generate`（`Viv.Contracts`）归一化后交给 `IRedisService`，Redis 连接异常包装为 `DistributedLockException`。
- 与工作单元同时标在一个方法上：锁在外层，先拿锁 → 开事务 → 提交 → 释放锁。
- 启动期校验（`DistributedLockRegistration.Resolve`）与工作单元同口径；未启用 Redis（`CacheOption` 非 Redis/Garnet）时标了特性也启动失败。

---

## 10. SSE 与限流

- **SSE**（`Viv.Engine.Hosting/Sse/`）：`Response.RunVivSseAsync(handler, traceId?, options?, ct?)` 写 `text/event-stream` 响应，逐帧 `id/event/data`，支持 `delta/done/error/canceled`、`retry`、15s 空闲心跳 `: hb`、有界 Channel 背压（默认 256）、单写信号量、错误脱敏、断开宽限 5s。详见 [docs/sse-flow.md](../../../docs/sse-flow.md)。
- **限流声明**（`Viv.Engine.Hosting/RateLimit/` 特性与清单构建，模型在 `Viv.Engine.Http/RateLimit/` 与 `Options/`）：`[VivRateLimit]` 与 `/_viv/ratelimits` 清单（规则校验见 §5.2）；清单端点标了 `ExcludeFromDescription`，**不出现在 OpenAPI / Scalar 文档里**；`VivRateLimitOptions` 是 `viv.ratelimit.json` 的模型。
- **限流执行**（`Viv.Engine.Gateway/RateLimit/`，网关管道内，认证前后各挂一次）：固定窗口，计数在 Redis（`IRateLimitCounter` / `RedisRateLimitCounter`），多副本共享配额；无 Redis 或 Redis 故障时退回本机分区限流（不会全放行）。规则来自 `viv.ratelimit.json` 的 `CustomRateLimit`：`DefaultRule`（无匹配条件，对所有请求生效）+ `Rules`（按服务短名 / 下游路径 / 方法匹配，叠加在默认规则之上，命中多条各记各的、任一超限即 429），并合并子服务通过 `[VivRateLimit]` 自动上报的清单。维度 `ip`/`global` 在认证前计，`user`/`appId`/`tenant` 认证后按 claims 计（匿名跳过）；`custom` 认证后由网关宿主注册的 `IVivRateLimitDimensionProvider`（`RateLimit/IVivRateLimitDimensionProvider.cs`）按 `CustomDimension` 取值（未注册实现编译期报错并忽略规则；抛异常按取不到值跳过并告警一次）；`CustomRateLimit.Whitelist` 支持 `Ip`（单 IP/CIDR）、`AppId`/`UserId`/`Tenant` 按维度豁免（`RateLimit/RateLimitWhitelist.cs`，命中只跳过同维度规则、不计数不写键，非法条目编译期告警忽略）；`IVivRateLimitGate`（`RateLimit/IVivRateLimitGate.cs`，无默认实现，宿主注册）在认证后、内置规则通过后逐个调用，只能否决（`VivRateLimitVerdict.Deny` → 429），异常/超时（`VivGateway:RateLimitGateTimeoutMilliseconds` 默认 1000）按放行并告警一次；计数键 `viv:rl:{规则名}:{维度}:{值}:{窗口片}`，路径模式不参与计数键；`PermitLimit <= 0` 表示对应规则不限流，`QueueLimit` 仅本机降级路径生效。

---

## 11. 健康检查与指标

- 健康检查（`VivRegister.RegisterHealthChecks`，仅对**真的装上了**的模块挂，避免关掉的模块恒 Unhealthy）：
  - `redis`：Redis/Garnet 启用时；
  - `database`：`DatabaseOption` 启用时（`DatabaseHealthCheck` 读连接串探活）；
  - `mqtt`：`MqttOption` 启用时；
  - `rabbitmq` / `pulsar`：`NanaOption` 启用时由 `NanaHealthChecks.Create` 按 `INanaTransport.HealthCheckName` 返回。
  全部带 `ready` 标签（`/alive` 只判断进程存活）。
- 指标读取：`IVivMeter`（`Viv.Contracts.Abstractions`）实现 `VivMeter`（`Metrics/VivMeter.cs`，单例）—— 常驻 `MeterListener`，按前缀 `Viv.` 自动收框架所有 meter（`Viv.Momo` / `Viv.Redis` / `Viv.Nana` / `Viv.Skirk.Outbox` 等），提供 `Meters`、`Snapshot()`、`Reset()`。新增 `Viv.*` meter 无需改这里；不引具体指标项目的常量。

---

## 12. 配置项

`VivOptions`（`Viv.Engine.Options`，`appsettings.json` 的 `VivOptions` 节；凭据类值在入库文件里都是空串，由 `appsettings.Development.json` 或环境变量补）：

| 节 | 类型（所在命名空间） | 说明 |
|---|---|---|
| `EnvOption` | `EnvOptions`（`Viv.Engine.Abstractions`） | 环境、服务名、显示名、短名、机器号、`ServiceType`、`InternalToken`、`AllowUnsignedInternalTrust`、`AiKeySecret`、`TrustedProxies`、`EnableHttpsRedirection` |
| `DIOptions` | `List<FilterTypeOptions>` | Service / Repository 扫描规则（并集） |
| `CacheOption` | `VivCacheOptions`（`Viv.Engine.Options`） | Redis / Garnet（含嵌套 `RedisOptions`） |
| `LogOption` | `LogOptions` | Serilog / no-op、Seq |
| `DatabaseOption` | `DatabaseOptions` | Momo 数据库配置 |
| `NanaOption` | `NanaOptions` | MQ、消费者、Saga |
| `OutboxOption` / `InboxOption` | `OutboxOptions` / `InboxOptions` | 发件箱 / 幂等 |
| `MqttOption` | `MqttOptions`（`Viv.Nana.Mqtt`） | MQTT 设备接入 |
| `TokenOption` | `TokenOptions`（`Viv.Contracts.Abstractions.Options`） | JWT 签发与验签 |
| `TickOption` | `TickOptions` | TickerQ |
| `KekeOption` | `KekeOptions` | HTTP 客户端 + gRPC/MagicOnion（嵌套 `GrpcOption`） |
| `CorsOption` | `CorsOptions`（`Viv.Engine.Options`） | 允许的 Origin |
| `S3Option` | `S3Options`（`Viv.Contracts.Abstractions.Options`） | 对象存储 |
| `SkirkOption` | `SkirkOption`（`Viv.Skirk.AsyncTask.Options`） | 异步任务 |
| `KinnaOption` | `KinnaModuleOptions`（`Viv.Kinna.Options`） | 长连接（`IsEnabled` + `Hubs` 数组，每个 Hub 一项，用 `HubName` 对应 `AddKinna<THub>`） |

`EnvOption` 关键项：

| 项 | 默认 | 说明 |
|---|---|---|
| `Env` | Development | 框架环境（与宿主 `ASPNETCORE_ENVIRONMENT` 是两回事，安全开关要求两者同时为 Development） |
| `ServiceName` / `ShortName` / `DisplayName` | — | 服务标识；短名只用于文档展示，网关路由短名看 `VivGateway:ShortNames` |
| `MachineId` | 0 | 雪花 ID 机器号 |
| `InternalToken` | 空 | 内部签名共享密钥；生产/带库/网关必配 |
| `AllowUnsignedInternalTrust` | false | Dev 双条件逃生，仅 HTTP 未签名头，仍不信任 holderId |
| `AiKeySecret` | 空 | 档位密钥加解密专用 AES 主钥匙；缺省回退 `InternalToken` 并告警 |
| `TrustedProxies` | null | 信任的代理 IP/CIDR；非 Development 容器部署必须配，否则转发头被丢弃 |
| `EnableHttpsRedirection` | false | 下游不应自己跳 https |

网关专属（`Viv.Engine.Gateway` 的 `VivGatewayOptions`）：`VivGateway`（`ShortNames`、`StreamActivityTimeoutSeconds=1800`、`RateLimitDiscoveryIntervalSeconds`、`RateLimitDiscoveryStaleSeconds`、`RateLimitGateTimeoutMilliseconds`）；限流：`viv.ratelimit.json` 的 `CustomRateLimit`（`DefaultRule` + `Rules`）。

---

## 13. 常见坑

- **认证开关不能只改配置**：`TokenOption` 可注册与否由 `VivJwtBearerHelper.CanRegister`（Hosting）判定，`AddVivApi` 与 `RunVivApi` 共用；匿名服务下绝不能调用 `UseAuthentication`。
- **`InternalToken` 配不一致**：网关签的 `x-request-token` 下游验不过 → 全部 `TokenEmpty` 或 gRPC `Unauthenticated`。密钥只认 `EnvOption.InternalToken`，不回落 `TokenOption.SecretKey`。
- **`EnableHttpsRedirection` 别随手打开**：会把请求 307 到下游自身 https 端口并丢掉网关前缀。
- **`AllowUnsignedInternalTrust` 只属于 Development**：入库的 `appsettings.json` 里 `Env=0` 不代表宿主是开发环境，`InternalTrustGuard` 同时看 `ASPNETCORE_ENVIRONMENT`。
- **代理失效是无声的**：`[VivUnitOfWork]` / `[VivDistributedLock]` 标在拦不到的位置（非 virtual、开放泛型、没按接口注册、自调用）就没有事务/锁；凡能静态判定的都在启动期抛，接口代理自调用仍需自己规避。
- **`AddVivConfig` 与 `AddVivConfigFromConfiguration` 二选一**：混用会得到两套绑定；动态模式下静态快照不刷新。
- **`[VivDependency]` 那条路不挂代理**：类代理注册在 `DIOptions` 扫描路径上；只靠 `IVivDependency` 自动注册的类型标 UoW/锁特性会在启动期报错。
- **配置节点为 null 不注册**：`appsettings.json` 里某配置段写成 `null` 时注入该类型会解析失败；`IsEnabled=false` 时配置仍可注入但模块未装。
- **`VivLocator.Initialize` 不可重入**：测试不要起真宿主，用 `EngineTestEnv` + `VivEngineStaticStateCollection`（禁并行）。

---

## 14. 测试

`src/Test/Viv.Engine.Tests`：`FrameworkArchitectureTests`（工程层号/引用边/slnx 全量检查）、`VivConfigBindingTests` / `VivModuleGateTests`、`UnitOfWorkTests` / `UnitOfWorkInterceptorTests` / `UnitOfWorkDatabaseTests`、`DistributedLockTests` / `LockKeyMagicTests`、`LocalEventTests` / `LocalEventFlushHostTests`、`VivSseStreamTests`、`VivMeterTests`、`VivExceptionFilterTests`、`GatewayRouteBuilderTests` / `GatewayQueryStrippingTests`、`DistributedRateLimitMiddlewareTests`、`InternalTrustGuardTests`、`VivAppBuilderTests`、`HealthCheckTests`、`JsonContractTests`（从 `Viv.Sandrone.Tests` 迁入）等。
并行策略由 `EngineTestEnv` + `VivEngineStaticStateCollection`（`DisableParallelization = true`）控制；集成测试（Testcontainers）见 `UnitOfWorkDatabaseTests`。
