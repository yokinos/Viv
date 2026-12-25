# HTTP 链路

客户端 → 网关 → 下游 HTTP API。所有普通 REST 调用（以及 SSE 的建连阶段）都走这条。
SSE 在响应阶段的分支见 [sse-flow.md](./sse-flow.md)；向其他服务的出站调用见 [rpc-flow.md](./rpc-flow.md)。

## 1. 总览

```mermaid
sequenceDiagram
    autonumber
    participant C as 客户端
    participant G as 网关 (YARP)
    participant A as 下游 API
    participant DB as 业务服务 / Momo

    C->>G: HTTP /{short}/api/** （Bearer JWT 可选）
    Note over G: RequestTrackMiddleware<br/>生成 traceId + holderId
    G->>G: JwtBearer 只解析不强制
    G->>G: 剥离伪造头/敏感 query → 回填 x-viv-* → HMAC 签名
    G->>A: YARP 转发（带 x-viv-*、x-request-token、x-trace-id）
    Note over A: RequestTrackMiddleware<br/>复用 traceId；holderId 验签通过才采用
    A->>A: UseAuthentication（可匿名则跳过）
    A->>A: VivContextMiddleware 水合 IVivContext
    A->>DB: 控制器 / 服务（租户过滤读 IVivContext）
    A-->>C: VivApiResult 信封（经网关原样返回）
    Note over A: finally Clear IVivContext / VivCallContext
```

## 2. 网关段（`VivStartGatewayExtensions.RunVivGateway`）

路由由 `VivGatewayRouteBuilder` 按 Aspire 服务发现生成，业务 API 是：

```
/{short}/api/{**catch-all}  →  /api/{**catch-all}
```

管道顺序（从外到内）：

1. `UseForwardedHeaders` —— 认 Aspire / 前置 LB 的转发头
2. `RequestTrackMiddleware` —— traceId 取当前 OTel span 的 `TraceId`（32 位小写 hex，无监听者时随机生成同格式），脱掉客户端 `x-trace-id` 后写入请求/响应头；**holderId 一律 `GenerateHolderId()`**
3. `ApiStartedMiddleware`
4. `UseWebSockets` —— 供 WebSocket / SignalR 透传用（见 [ws-flow.md](./ws-flow.md)）
5. `UseCors`（开发环境先挂 PNA 预检中间件）
6. `DistributedRateLimitMiddleware`
7. `UseAuthentication` —— JwtBearer 只解析不强制；`/ws/**` 额外允许 `access_token` 查询参数（仅此路径）
8. `UseAuthorization`
9. `UseOutputCache`
10. **上下文头注入中间件**：
    - 无条件剥离客户端带来的 `x-viv-appid/subjectid/userid/servicename/holderid` 与 `x-request-token`；
    - 剥离客户端 query 里的身份参数与令牌：`subjectId`、`userId`、`appId`、`access_token`、`refresh_token`、`id_token`；
    - 若 `User.Identity.IsAuthenticated`：从 claims 回填 `x-viv-userid`、`x-viv-appid`、`x-viv-subjectid`，`x-viv-servicename` 取本网关 `EnvOption.ServiceName`，`x-viv-holderid` 取当前 `VivCallContext.HolderId`；
    - 调 `RequestTokenResolver.SignContextHeaders` 对 5 个头值签名，写入 `x-request-token`；
    - 未认证：不注入也不签名，交给下游自己判（通常落到 `[Authorize]` 401 或放行匿名端点）。
11. `MapReverseProxy` → YARP 转发。负载均衡策略 `VivKinnaUserAffinity`（`KinnaUserAffinityLoadBalancingPolicy`）：`/ws/**` 按已认证用户的 `(SubjectId, UserId)` 稳定哈希粘到同一后端（同一用户的 PC/小程序/App 同机，供 Kinna 路由目录定向投递），其余 HTTP 请求退回轮询。

YARP cluster 统一配 `AllowResponseBuffering = false`、`ActivityTimeout` 默认 30 分钟（`VivGateway:StreamActivityTimeoutSeconds`，对同一服务的 api / docs / ws 一起生效）。

## 3. 下游 API 段（`VivStartApiExtensions.RunVivApi`）

管道顺序：

1. `UseForwardedHeaders`
2. 开发环境：`MapOpenApi` + Scalar
3. `RequestTrackMiddleware`（非网关）：
   - traceId 优先复用上游 `x-trace-id`，没有则取当前 OTel span 的 `TraceId`（32 位小写 hex，无监听者时随机生成）；同时写响应头与 `Serilog LogContext`
   - holderId 只有 `RequestTokenResolver.TryGetTrustedHolderId`（验签通过且非空）才 `SetHolderId(上游值)`，否则 `GenerateHolderId()`
   - `finally VivCallContext.Clear()`
4. `UseStaticFiles` → `UseRouting` → `UseCors`
5. `UseAuthentication`（`TokenOption` 未配置的匿名服务跳过）
6. `VivContextMiddleware`（见下）
7. `LocalEventFlushMiddleware`（非 MVC 端点的本地事件兜底；必须在 `VivContextMiddleware` 之内，Flush 时还要能拿到租户）
8. `UseAuthorization`
9. `MapControllers` / gRPC / MagicOnion 端点

### 3.1 `VivContextMiddleware` 判定

`DefaultVivContextProvider.ShouldSkip(context)` 为 true 时走 legacy 分支：从请求体按 `VivRequest` 读 `AppId`（仅 `application/json` 且 `ContentLength > 0`），设 `{ AppId, TraceId }`；否则不设。
跳过的条件：无 endpoint（含 gRPC）、端点有 `[AllowAnonymous]`、无 `IHttpMethodMetadata`、路径不以 `/api` 开头。

不跳过（`/api/**` 且需认证）时 `GetContextAsync` 按顺序取：

```
1. RequestTokenResolver.GetContextFromHeaders(context)
   - 配了 InternalToken：必须验签通过，失败返回 null
   - 没配 InternalToken：只有 InternalTrustGuard.AllowsUnsignedHeaders()（Dev 双条件 + 显式逃生）才放行；
     此时不信任 holderId
   - 要求 x-viv-appid > 0 且 x-viv-userid > 0；subjectid 可为 0
   - 配了密钥时把 x-viv-holderid 写入快照
2. 回落 RequestTokenResolver.GetContextFromTokenAsync(context)
   - 依赖 UseAuthentication(JwtBearer) 已填充 HttpContext.User
   - 要求已认证、sub/NameIdentifier > 0、AppId claim > 0；SubjectId 可缺省
   - HolderId 取当前 VivCallContext.HolderId
3. 两者都拿不到 → model 为 null → 返回 TokenEmpty 信封，短路不再进控制器
```

拿到 model 后 `vivContext.SetSnapshot(model)`，请求结束在 `finally` 里 `vivContext.Clear()`。
**无论是否跳过都会 Clear。**

### 3.2 MVC 过滤器（`AddMvc` 注册，外层到内层）

| 过滤器 | 作用 |
|---|---|
| `VivExceptionFilterAttribute` | 异常 → `VivApiResult` 错误信封：`VivBusinessException` → `ServerError`（带 Output），`DistributedLockException` → `BusyError`，`VivConnectionException` 按外层类型映射（如 -501） |
| `VivApiResultFilterAttribute` | 占位过滤器；HTTP 状态码白名单透传实际在 `VivApiResult.ExecuteResultAsync` 内按 `VivRunDefine.AllowedHttpStatusCodes` 处理 |
| `LocalEventFlushFilterAttribute` | 按业务成败 Flush / Discard 本地事件队列；失败信封也判失败 |

## 4. 出站与清理

- 进程内后续服务调用（gRPC / MagicOnion）由拦截器自动带身份头，见 [rpc-flow.md](./rpc-flow.md)。
- 发布消息（Nana / Outbox）会把 `IVivContext.GetRawSnapshot()?.Clone()` 放进信封，`HolderId` 为空时用 `VivCallContext.HolderId` 补。
- 请求结束：`VivContextMiddleware.finally` 清 `IVivContext`，`RequestTrackMiddleware.finally` 清 `VivCallContext`。

## 5. 常见坑

- **绕过网关直连下游**：没有签名头就过不了 `GetContextFromHeaders`；如果下游配了 `InternalToken` 且没带合法 JWT，会直接 `TokenEmpty`。
- **匿名端点需要上下文**：`[AllowAnonymous]` 会让 `VivContextMiddleware` 跳过，`IVivContext` 为空；要上下文又允许匿名，去掉特性或在业务内自行取。
- **query 里的 token / 身份参数**：网关转发前已剥掉，别再依赖下游读 query 里的 `access_token`。
- **改头名**：必须改 `VivHeaderContract` 单一来源；头名不进签名，但测试里不要写死旧大小写字面量。

## 6. 相关文件

| 角色 | 文件 |
|---|---|
| 头契约 | `src/Banshee/Viv.Contracts/VivHeaderContract.cs` |
| 签名 | `src/Banshee/Viv.Contracts/VivRequestToken.cs` |
| 网关管道 | `src/Banshee/Viv.Engine.Gateway/VivStartGatewayExtensions.cs`、`VivGatewayRouteBuilder.cs` |
| 请求追踪 | `src/Banshee/Viv.Engine.Http/Middleware/RequestTrackMiddleware.cs` |
| 上下文水合 | `src/Banshee/Viv.Engine.Hosting/Middleware/VivContextMiddleware.cs`、`src/Banshee/Viv.Engine.Http/DefaultVivContextProvider.cs`、`Power/RequestTokenResolver.cs` |
| 启动守卫 | `src/Banshee/Viv.Engine/Power/InternalTrustGuard.cs` |
| API 管道 | `src/Banshee/Viv.Engine.Hosting/VivStartApiExtensions.cs` |
| 测试 | `src/Test/Viv.Engine.Tests/VivRunDefineTests.cs` |
