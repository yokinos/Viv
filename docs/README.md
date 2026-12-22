# Viv 链路文档

按传输方式拆开的端到端链路说明，聚焦「请求怎么进来、身份/上下文怎么传、每一跳由谁负责」。

| 文档 | 覆盖 |
|---|---|
| [http-flow.md](./http-flow.md) | 客户端 → 网关 → 下游 HTTP API（含 MVC 过滤器和响应出口） |
| [ws-flow.md](./ws-flow.md) | WebSocket：SignalR Hub 与原生 WebSocket（Kinna） |
| [sse-flow.md](./sse-flow.md) | SSE 流式响应（`text/event-stream`） |
| [rpc-flow.md](./rpc-flow.md) | 服务间 RPC：gRPC 与 MagicOnion（Keke） |
| [mq-flow.md](./mq-flow.md) | MQ 事件：发送、Outbox、消费、去重、本地事件（Nana / Outbox） |
| [ratelimit-flow.md](./ratelimit-flow.md) | 限流：多规则匹配、维度/白名单/自定义扩展、Redis 计数与降级、子服务特性上报 `/_viv/ratelimits` |

## 共用约定（四篇都适用）

### 1. 上下文模型

| 载体 | 装什么 | 生命周期 | 实现 |
|---|---|---|---|
| `IVivContext` / `IVivContextAccessor` | 身份快照 `VivContextContent`：`AppId`、`SubjectId`（=TenantId）、`UserId`、`TraceId`、`HolderId` | Scoped + AsyncLocal | `Viv.Sandrone/Impl/VivContext.cs` |
| `VivCallContext` | 瞬态标识：`TraceId`、`HolderId` | 静态 AsyncLocal | `Viv.Contracts/VivCallContext.cs` |

- `IVivContext` 是业务读租户/用户的地方（Momo 的租户过滤也从这里取），请求/消息结束必须 `Clear()`。
- `VivCallContext` 只表示「这次调用是谁发起的」，不承担身份；请求入口写、出口清。

### 2. 头契约（单一来源）

定义在 `src/Banshee/Viv.Contracts/Interface/VivHeaderContract.cs`，`VivRunDefine` 仅作别名：

| 头名 | 含义 | 备注 |
|---|---|---|
| `x-viv-appid` | 客户端 AppId | 必须为正整数才算有效身份 |
| `x-viv-subjectid` | 主体 Id（TenantId / CompanyId / OrgId） | 可以为 0 |
| `x-viv-userid` | 登录用户 Id | 必须为正整数才算有效身份 |
| `x-viv-servicename` | 调用方服务名 | 参与签名 |
| `x-viv-holderid` | 分布式锁持有者 Id | 只信任验签通过的值 |
| `x-request-token` | 上述 5 个值的 HMAC-SHA256 签名 | 不参与自身签名 |
| `x-trace-id` | 链路追踪 Id | 只做日志串联，不参与签名、不进鉴权 |

HTTP 头大小写不敏感；gRPC metadata 键统一小写（`VivIdentityHeaders.Key`）。

### 3. 签名算法（`Viv.Contracts/VivRequestToken.cs`）

- 载荷：`appId\nsubjectId\nuserId\nserviceName\nholderId\nunixTimestamp`（固定顺序，`\n` 分隔）。
- 结果：`HMACSHA256(secret)` → Base64，线上格式 `{unixSeconds}:{base64}`。
- 密钥：只取 `VivOptions:EnvOption:InternalToken`，不复用 JWT 密钥。
- 时效：过去超过 `MaxReplayAgeSeconds = 300` 秒、或时间戳在未来超过 `MaxFutureSkewSeconds = 60` 秒均拒绝。
- 不签头名，只签头值 —— 改名不影响签名。

### 4. 信任根与启动守卫

- HTTP：**网关是唯一信任根**，认证后回填身份头并签名；下游验签通过才信。
- RPC：调用方服务用同一个 `InternalToken` 现场重签，服务端验签。
- 消息：可信来自信封本身，发布方从 `IVivContext` 克隆快照放进 `NanaEnvelope.Context`。
- 启动期由 `InternalTrustGuard` 把关：生产/预发/测试、带库或网关宿主要求必须配 `InternalToken`；
  只有「宿主环境与 `EnvOption.Env` 同时为 Development」才允许 `AllowUnsignedInternalTrust` 逃生，
  且逃生时 HTTP 只放行未签名头、仍不信任 `holderId`。
