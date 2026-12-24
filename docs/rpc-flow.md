# 服务间 RPC 链路（gRPC / MagicOnion）

框架内服务互调走 `Viv.Keke`，两种传输**不经网关**，走独立的严格 HTTP/2 端口，靠 Aspire 服务发现直连。
身份头与 HTTP 是同一份契约（`VivHeaderContract`）和同一套签名（`VivRequestToken`），由客户端拦截器现场重签。

## 1. 端口与协议配置

```json
"VivOptions": {
  "KekeOption": {
    "GrpcOption": { "Port": 50051, "Protocol": "Both" }   // None | Grpc | MagicOnion | Both
  }
}
```

- `AddVivApi` 中按 `GrpcOption.Protocol != None` 调 `AddVivGrpcKestrel(Port, enableGrpcServer)`：
  - 专用端口严格 `HttpProtocols.Http2`（明文 h2c）；
  - REST 端口被显式重绑为 `Http1`（gRPC 需要 h2c prior-knowledge，两者不能共用）。
- `Protocol` 是唯一开关：`ServesGrpc` / `ServesMagicOnion` 决定注册并映射哪一侧服务端。
- 客户端地址：走服务发现时是 `http://_grpc.{服务名}`（端点名 `grpc`）。

## 2. 服务端注册

| | gRPC | MagicOnion |
|---|---|---|
| 服务端装配 | `AddVivGrpcServer`（`o.Interceptors.Add(typeof(VivGrpcServerInterceptor))`） | `AddVivMagicOnionServer`（`options.GlobalFilters.Add<VivIdentityFilter>()`） |
| 服务发现 | `VivGrpcDiscovery`：扫基类链上带 `[BindServiceMethod]` 的具体实现，`AddScoped` + `MapGrpcService<T>` | `MapMagicOnionService()`：MagicOnion 自扫 `IService<T>` 实现 |
| 身份处理 | `VivGrpcServerInterceptor`（四种调用形态全部拦截） | `VivIdentityFilter`（全局 Filter） |
| 失败映射 | `VivIdentityException` → `RpcException(StatusCode.Unauthenticated)` | 同左（`ValidateOrThrow`） |

两侧都只是「壳」：验签与还原共用 `VivIdentityValidator.Validate`。

## 3. 客户端注册

| | gRPC | MagicOnion |
|---|---|---|
| 注册入口 | `services.AddVivGrpcClient<TClient>(addressOrServiceName, useServiceDiscovery, timeout)` | `services.AddVivMagicOnionClient()`（注册单例 `IClientFilter`）+ `services.CreateClient<T>(option)` |
| 注入点 | `AddInterceptor<VivGrpcInterceptor>()`（transient） | `MagicOnionClient.Create<T>(channel, filters)` |
| 通道 | `AddGrpcClient`（可叠 Aspire 服务发现） | 自建 `GrpcChannel`，`HttpMessageHandler` 走 `IHttpClientFactory`（复用服务发现与弹性管道） |
| 代理装配 | 各服务代理包（`Viv.Xxx.Proxy`）实现 `IVivRpcProxyModule` + `IVivRpcTransport`；`AddVivRpcProxies` 扫模块并绑定 `VivProxies:{Key}`（`ServiceName` 默认值、超时下限保护） | 同左 |

## 4. 身份头构造与传输

**客户端**（`VivIdentityHeaders.Build`，两种传输共用）：

```
VivIdentityValues =
  AppId/SubjectId/UserId ← 当前 IVivContext 快照（或 AsyncLocal 访问器）
  ServiceName            ← VivInternalTokenOptions.ServiceName
  HolderId               ← VivCallContext.HolderId
  TraceId                ← VivCallContext.TraceId（空则不带）
  RequestToken           ← 配了 InternalToken 才 Sign(5 值, 当前时间)
```

写入 metadata：键统一小写（`VivIdentityHeaders.Key`）。

| 差异 | gRPC（`VivGrpcInterceptor`） | MagicOnion（`VivIdentityClientFilter`） |
|---|---|---|
| 写语义 | **缺了才加**（已有不覆盖，尊重调用方显式设置） | **覆盖**（按 key 忽略大小写先删再加） |
| 原因 | metadata 每次构造 | 客户端 / `CallOptions.Headers` 复用，追加会让旧签名累积 |
| 依赖 | `IVivContext`（Scoped） | `IVivContextAccessor`（单例 + AsyncLocal，避免 captive dependency） |

## 5. 服务端验签与上下文还原

`VivIdentityValidator.Validate(readHeader, tokenOptions)`：

```
1. tokenOptions.InternalToken 为空 → 返回 Empty（不验签、不灌上下文、不拒绝；本地开发兼容）
2. 读原始字符串：x-viv-appid / subjectid / userid / servicename / holderid / x-request-token
   （验签用原始字符串，不能先 parse 再回填，否则 "0" 与数字格式对不上）
3. VivRequestToken.TryVerify 失败（缺签名 / 不匹配 / 超 300s / 未来超 60s）
   → 抛 VivIdentityException("未通过内部签名校验") → 传输层映射 Unauthenticated
4. appid 解析失败或 <= 0 → 返回 Empty（调用继续，上下文保持空）
5. 返回 VivContextContent { AppId, SubjectId(正数否则 0), UserId(正数否则 0), HolderId }
```

通过后写入本次调用的作用域：

- `VivContext`（从请求作用域 `GetRequiredService<IVivContext>()`）`SetSnapshot(content)`；
- `VivCallContext.SetHolderId(result.HolderId)`（有值时）。

**拦截器 / Filter 自己不清理上下文**：请求外层 `VivContextMiddleware.finally` 清 `IVivContext`、`RequestTrackMiddleware.finally` 清 `VivCallContext`。

## 6. 端到端时序

```mermaid
sequenceDiagram
    autonumber
    participant S as 调用方服务（API/Worker）
    participant I as 客户端拦截器 / Filter
    participant T as 传输（h2c :GrpcPort）
    participant V as 服务端拦截器 / Filter
    participant C as 业务实现（IVivContext / Momo）

    S->>I: 发起 gRPC / MagicOnion 调用
    I->>I: VivIdentityHeaders.Build：取快照 + HolderId/TraceId + 现场 Sign
    I->>T: metadata：x-viv-*（小写键）+ x-request-token
    Note over T: aspnetcore 管道同端口跑：<br/>RequestTrackMiddleware（traceId、验签采纳上游 holder）<br/>VivContextMiddleware 对 /api 以外跳过
    T->>V: 请求进入服务端拦截器
    V->>V: VivIdentityValidator.Validate → 失败 Unauthenticated
    V->>C: IVivContext.SetSnapshot + VivCallContext.SetHolderId
    C-->>S: 返回结果
    Note over T: 请求结束：外层中间件 finally Clear
```

> 注：gRPC metadata 会映射到 HTTP/2 请求头，因此下游 `RequestTrackMiddleware` 也能读到 `x-trace-id`（复用同一链路）并通过验签采纳 `x-viv-holderid`；服务端拦截器随后再独立校验一次，两边结论一致。

## 7. 例外：服务间 HTTP（`VivHttpClient`）

- `VivHttpClient`（`Viv.Keke.Http`）**不会自动注入** `x-viv-*`，只有调用方显式传 `headers` 才带。
- 现有用例是登录中心内部签发：`SignGateInternalAuth.CreateHeaders(serviceName, internalToken)` 构造 `x-viv-servicename` + `x-request-token`（AppId/SubjectId/UserId/HolderId 固定 `"0"`，只签服务名 + 时间戳），`SignGateClient` 通过 headers 传入；服务端 `TokenController.MintAsync` 是 `[AllowAnonymous]`，自己调 `TryAuthenticate` 验签拿调用方。它不走 `VivContextMiddleware` 的身份水合。
- 新加内部 HTTP 调用若需要身份透传，需自行按同一套契约签名，或改走 gRPC / MagicOnion。

## 8. 常见坑

- **漏挂拦截器 / 全局 Filter**：服务端不报错，只是 `IVivContext` 静默为空（租户过滤失效）。MagicOnion 必须走 `AddVivMagicOnionServer` 的全局注册。
- **服务端未配 `InternalToken`**：按设计「失败闭合但不拒绝」，不灌上下文；生产环境由 `InternalTrustGuard` 拦住。
- **gRPC 与 REST 共用端口**：不行，必须 `AddVivGrpcKestrel` 分端口（明文 h2c 与 HTTP/1.1 冲突）。
- **MagicOnion client 复用同一实例**：签名每次调用重签且覆盖，不要自己在 `CallOptions.Headers` 上追加。
- **请求带旧签名**：签名有效期 300 秒，长耗时任务在调用前才构造调用，不要提前签好挂着。

## 9. 相关文件

| 角色 | 文件 |
|---|---|
| 头与签名工具 | `src/Banshee/Viv.Keke/Identity/VivIdentityHeaders.cs`、`VivIdentityValues.cs`、`VivIdentityValidator.cs`、`VivIdentityException.cs` |
| gRPC 客户端/服务端 | `src/Banshee/Viv.Keke.Grpc/VivGrpcInterceptor.cs`、`VivGrpcServerInterceptor.cs`、`VivGrpcExtensions.cs`、`VivGrpcServerExtensions.cs`、`VivGrpcDiscovery.cs` |
| MagicOnion | `src/Banshee/Viv.Keke.MagicOnion/Filters/VivIdentityClientFilter.cs`、`VivIdentityFilter.cs`、`src/Banshee/Viv.Keke.MagicOnion/VivMagicOnionClientExtensions.cs`、`VivMagicOnionServerExtensions.cs` |
| 配置与代理 | `src/Banshee/Viv.Keke/KekeOptions.cs`、`KekeRegister.cs`、`Proxies/*` |
| 宿主接线 | `src/Banshee/Viv.Engine.Hosting/VivStartApiExtensions.cs` |
| 内部 HTTP 例外 | `src/Vivian/Viv.SignGate.Proxy/Security/SignGateInternalAuth.cs`、`Clients/SignGateClient.cs`、`src/Vivian/Viv.SignGate.Api/Controllers/TokenController.cs` |
| 测试 | `src/Test/Viv.Keke.Tests/VivGrpcInterceptorTests.cs`、`VivIdentityClientFilterTests.cs`、`VivIdentityFilterTests.cs`、`VivIdentityValuesTests.cs`、`VivIdentityValidatorTests.cs` |
