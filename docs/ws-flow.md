# WebSocket / SignalR 链路

长连接层是 `Viv.Kinna`。一个 Hub 一套运行时状态，**SignalR** 与**原生 WebSocket** 两条传输共用同一本连接表、同一套准入与协议语义；Herta 的两个入口 `ChatHub` / `LineHub` 是两个独立 Hub（各自连接表、组表、配置段）。

## 1. 入口与路由

| 客户端连网关 | 网关改写 | 到达下游（Herta.Link 配置） | 传输 |
|---|---|---|---|
| `wss://gateway/ws/hertalink/chat`（+ `/chat/negotiate`） | `/chat**` | `/chat`（`HubPath`） | SignalR |
| `wss://gateway/ws/hertalink/chat-ws` | `/chat-ws` | `/chat-ws`（`WebSocketPath`） | 原生 WebSocket |
| `wss://gateway/ws/hertalink/line` | `/line` | `/line`（`KinnaOption:Hubs` 数组中 `HubName=LineHub` 的 `HubPath`） | SignalR |
| `wss://gateway/ws/hertalink/line-ws` | `/line-ws` | `/line-ws`（`KinnaOption:Hubs` 数组中 `HubName=LineHub` 的 `WebSocketPath`） | 原生 WebSocket |

网关路由规则：`/ws/{short}/{**catch-all} → /{**catch-all}`（`VivGatewayRouteBuilder`），不挂 `AuthorizationPolicy`。
下游装配与挂载点（`Viv.Herta.Link/Program.cs`）：`builder.Services.AddKinnaFromAssembly<HertaKinnaAssembly>(...)` 直接写在 `Program` 里（不再包一层 `AddHertaLink`），按程序集扫描实例化的 Hub 清单（`IKinnaHubCatalog`），每个 Hub 固定按 `AddKinna` → `AddKinnaSignalR` → `AddKinnaWebSockets` → `AddKinnaPusher` 自动装齐，并声明端口选项（`HertaIdentityResolver<>` / `HertaKinnaAdmission<>`）；`app.MapKinnaHubs()` 再调各传输的 `IKinnaEndpointMapper`，SignalR 与原生 WebSocket 一起映射，宿主不手写每个 Hub 的 Add / Map；未继承 `KinnaHubBase<Self>` 的 Hub 扫不到（启动告警），准入漏替换由 `KinnaAssemblyPortGuard` 拒绝启动。

## 2. 网关段

管道与 [http-flow.md](./http-flow.md) 相同，WS 特有的三点：

1. `UseWebSockets` 在网关管道靠前，供升级透传。
2. `RequestTrackMiddleware` 照常生成 traceId + holderId（网关是信任根）。
3. 上下文头注入中间件照常剥离客户端 `x-viv-*` / 敏感 query、按已认证 claims 回填并签名；
   其中 `access_token` 查询参数**只在路径以 `/ws` 开头时**由 JwtBearer 读取（`AddAccessTokenFromQuery`），
   认证完成后 `access_token` 已被当敏感 query 剥掉，转发给下游的是签名头。
4. YARP cluster `AllowResponseBuffering = false`、`ActivityTimeout` 默认 30 分钟（`VivGateway:StreamActivityTimeoutSeconds`）。

## 3. 下游段：身份与准入（Kinna 自己解析）

下游 API 管道（`RunVivApi`）会跑 `RequestTrackMiddleware`、`UseAuthentication`、`VivContextMiddleware`，但 `/chat`、`/chat-ws` 不是 `/api` 路径，`VivContextMiddleware` 跳过（legacy body 分支对空 body 不设快照）。**身份由 Kinna 的端口按连接解析，不靠 `IVivContext`**：

```
IKinnaIdentityResolver<THub>.ResolveAsync(HttpContext)
  ├─ 1) RequestTokenResolver.GetContextFromHeaders   // 网关注入的 x-viv-* + x-request-token，验签通过才信
  └─ 2) RequestTokenResolver.GetContextFromTokenAsync // 直连时回落 JWT claims（需已认证）
→ VivContextContent? identity
```

Herta 实现：`HertaIdentityResolver<THub>`；准入：`HertaKinnaAdmission<THub>` → `HertaLinkAdmission.CheckAsync`：

```
identity 非空 → AppId > 0 → SubjectId > 0 且 UserId > 0 → RPC 调 Apex IProxyApexAppService.CheckAppAsync(AppId)
```

两条传输共用这一对实现（`Program.cs` 的 `AddKinnaFromAssembly<HertaKinnaAssembly>` 里替换框架默认准入），换传输不换判定。

## 4. 建连时序

```mermaid
sequenceDiagram
    autonumber
    participant C as 客户端
    participant G as 网关
    participant L as Herta.Link (Hub / WS 端点)

    C->>G: wss://.../ws/hertalink/chat（access_token 或 Authorization）
    G->>G: JWT 解析 → 回填 x-viv-* → 签名 → 剥 access_token
    G->>L: 升级请求 + 签名头
    Note over L: SignalR: Hub.OnConnectedAsync<br/>原生 WS: KinnaWebSocketEndpoint.HandleAsync
    L->>L: 身份解析（头优先 → JWT 回落）
    L->>L: 准入（HertaKinnaAdmission → Apex CheckAppAsync）
    L->>L: 登记连接表（SingleConnectionPerApp 先踢同 AppId 旧连接）
    L->>C: 回调 onRegistered 发握手帧 Connected（早于加组）
    L->>L: 加组（群成员查询失败只丢群消息，不断连接）
    L->>L: 读循环：Ping 续租 / Ack / Resync（上行限流）
```

两条传输的差异只在「壳」：

| | SignalR | 原生 WebSocket |
|---|---|---|
| 入口 | `KinnaHubBase<THub>.OnConnectedAsync` | `KinnaWebSocketEndpoint<THub>.HandleAsync` |
| 拒绝方式 | `Context.Abort()` | 升级前直接 HTTP 状态码：无 resolver 503、无身份 403、准入拒绝 403、子协议不支持 400 |
| 子协议 | 无 | `Sec-WebSocket-Protocol` 协商 `kinna.v1`（客户端声明了不认识的版本则 400） |
| 上行 | 方法调用 `Ping()` / `Ack(long[])` / `Resync(long?)` | JSON 帧 `{"type":"ping"}` 等，显式回帧 `Pong` / `Ack` / `Resync` |
| 下行 | `Clients.SendAsync(method, payload)` | 信封 `{"method":"…","args":[…]}` |
| 作用域 | Hub 每次调用一个作用域 | 每条消息单独开 `IServiceScope`（Scoped 协调器不跨长连接持有） |

握手帧先于业务帧：`RegisterAsync` 的 `onRegistered` 回调在「已登记、未加组」这一刻发出，保证客户端第一条业务帧不会早于 `Connected`。

## 5. 保活与上行

| 项 | 默认 | 说明 |
|---|---|---|
| 协议层 ping | 30s | Kestrel `WebSocketKeepAliveSeconds`，发现 TCP 半开 |
| 租约 | 90s | 客户端 `Ping` 续租（`EntryTtlSeconds`） |
| 清扫 | 60s | `KinnaConnectionLeaseSweeper` 摘过期连接、扣在线态、软踢 |
| 命令配额 | 20 次 / 10s | Ack / Resync（`UplinkPermitLimit`） |
| 心跳配额 | 60 次 / 10s | Ping（`UplinkHeartbeatPermitLimit`） |

- 表里已无此连接时，`Ping` 先回 `Pong(Alive=false)` 并发软踢帧，再主动关闭（只回字段不断开会留一条收不到消息的死连接）。
- 原生连接慢消费者：待发队列满（`WebSocketQueueCapacity` 默认 512）直接断开，客户端重连走 `Resync`。

## 6. 推送链路（下行）

```mermaid
flowchart LR
    B[业务服务] --> P[IKinnaPusher / 事件消费]
    P --> D[KinnaDispatcher]
    D --> S[IKinnaClientSender]
    S -->|先：非本机原生| R[SignalR HubContext]
    S -->|后：本机原生连接入队| N[KinnaWebSocketRegistry]
    R --> C1[客户端]
    N --> C2[客户端]
```

- 分流看 `KinnaWebSocketRegistry.IsLocal`（连接表），**不看 Id 前缀**（`ws:` 前缀仅排障约定）。
- 一次投递同时命中两种传输：先 SignalR、后原生入队 —— SignalR 可能抛异常，反过来会导致原生连接收到重复消息。
- 跨副本：网关 `/ws/**` 按登录用户 `(SubjectId, UserId)` 亲和到同一实例；推送事件共享订阅（单副本消费），单聊按 `IKinnaRouteDirectory` 查所属实例定向投递（Redis 通道单播，本地直发），群消息广播后各实例推本地组员；未注入目录/通道或旧链路退回 `ConsumerTopology.PerInstance` 全量投递 + 本机过滤。踢人走可选 `IKinnaKickBus`。

## 7. 关闭

- 软踢：先入队 `ForceDisconnect` 帧，排空后正常关闭；关闭码 1000。
- 停机：原生连接注册 `ApplicationStopping → registry.AbortAll`；SignalR 侧由 Kestrel / Hub 生命周期收尾。原生侧停机帧用 1012，其余路径关闭码见 `Viv.Kinna/README.md §4.3`。
- `OnDisconnectedAsync` / 读循环退出 → `coordinator.UnregisterAsync` 摘表。

## 8. 常见坑

- **下游直接暴露 `/chat` / `/chat-ws` 且无 `InternalToken`**：`HertaIdentityResolver` 拿不到可信身份 → 准入拒绝（无身份 403 / SignalR Abort）。
- **`VivContextMiddleware` 不管长连接身份**：别在 Hub 里指望注入的 `IVivContext` 有值，用 `identity` 或自己按解析结果使用；Kinna 不把身份写回 `IVivContext` 共享给并发的多条消息。
- **多个 Hub 的 `HubPath` / `WebSocketPath` 不能撞车**：撞了启动报重复端点。
- **原生 WS 与 SignalR 同一用户会各算一条连接**：业务统计在线态时要按连接表口径，不是「一人一条」。
- **新 Hub 必须继承 `KinnaHubBase<THub>`**：不继承也能编译、握手成功，但连接不进表，推送和清扫都找不到它（`MapKinnaHub` 启动时会打 Warning）。

## 9. 相关文件

| 角色 | 文件 |
|---|---|
| Hub 基类 | `src/Banshee/Viv.Kinna.SignalR/KinnaHubBase.cs` |
| 原生 WS 端点 | `src/Banshee/Viv.Kinna.WebSockets/KinnaWebSocketEndpoint.cs` |
| 注册与挂载 | `src/Banshee/Viv.Kinna.Hosting/KinnaAssemblyHostingExtensions.cs`、`src/Banshee/Viv.Kinna/Extensions/KinnaServiceCollectionExtensions.cs`、`src/Banshee/Viv.Kinna.SignalR/KinnaSignalRServiceCollectionExtensions.cs`、`src/Banshee/Viv.Kinna.WebSockets/KinnaWebSocketApplicationExtensions.cs` |
| 连接/协调/清扫 | `src/Banshee/Viv.Kinna/Connections/*`、`src/Banshee/Viv.Kinna.Abstractions/Connections/*` |
| 下行分发 | `src/Banshee/Viv.Kinna/Dispatch/*`、`src/Banshee/Viv.Kinna.WebSockets/CompositeKinnaClientSender.cs` |
| 协议契约 | `src/Banshee/Viv.Kinna.Abstractions/Contracts/*` |
| Herta 入口 | `src/Vivian/Viv.Herta.Link/Program.cs`、`HertaKinnaAssembly.cs`、`Hubs/ChatHub.cs`、`Hubs/LineHub.cs`、`Adapters/HertaIdentityResolver.cs`、`Adapters/HertaKinnaAdmission.cs`、`Hubs/HertaLinkAdmission.cs` |
| 网关 WS 路由 | `src/Banshee/Viv.Engine.Gateway/VivStartGatewayExtensions.cs`、`VivGatewayRouteBuilder.cs` |
| 详细语义 | `src/Banshee/Viv.Kinna/README.md` |
