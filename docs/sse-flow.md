# SSE 链路

SSE 不是独立传输，而是「HTTP 请求 + `text/event-stream` 长响应」。
**建连与鉴权完全复用 [http-flow.md](./http-flow.md)**；本文只写 SSE 独有的响应阶段。

## 1. 总览

```mermaid
sequenceDiagram
    autonumber
    participant C as 客户端（EventSource / fetch） 
    participant G as 网关 (YARP)
    participant A as 下游 API + 控制器
    participant S as VivSseSession / Writer

    C->>G: POST /{short}/api/.../stream（Authorization）
    Note over G: RequestTrackMiddleware<br/>JWT 解析 → 回填并签名 x-viv-* → 剥离敏感 query
    G->>A: 转发（AllowResponseBuffering=false，ActivityTimeout 30m）
    Note over A: RequestTrackMiddleware → UseAuthentication<br/>VivContextMiddleware 水合 IVivContext（含 TraceId）
    A->>S: Response.RunVivSseAsync(handler, traceId: IVivContext.TraceId)
    S-->>C: 200 + text/event-stream（逐帧 flush）
    loop 业务生产帧
        S-->>C: id / event: delta / data: {delta,seq}
    end
    S-->>C: event: done（或 error / canceled）
    Note over A: 结束时 Clear IVivContext / VivCallContext
```

## 2. 入口与业务写法

控制器直接写响应，**不返回 `IActionResult`、不入 `VivApiResult` 信封**（MVC 过滤器仍包裹 action，但响应已由 SSE 自己写）。示例：`Viv.Mobius.Api/Controllers/ConversationsController.cs` 的 `StreamAsync`：

```csharp
[HttpPost("{conversationKey:guid}/stream")]
public async Task StreamAsync(Guid conversationKey, [FromBody] SendMessageRequest request, CancellationToken cancellationToken)
{
    await Response.RunVivSseAsync(async (session, token) =>
    {
        await foreach (var chunk in _chat.StreamQueuedTurnAsync(conversationKey, request, token))
        {
            if (chunk.IsError) { await session.FailAsync(chunk.Error!); return; }
            if (!await session.SendDeltaAsync(chunk.Text!)) return;   // 会话已关 → 停止拉取
        }
    }, traceId: _context.TraceId, cancellationToken: cancellationToken);
}
```

`RunVivSseAsync` 三种重载：带 `CancellationToken` 的 handler、无 token 的 handler、直接消费 `IAsyncEnumerable<string>`（末帧自动补 `done`，可传 `summaryFactory`）。

## 3. 响应头（`VivSseExtensions.UseVivSse`）

| 头 | 值 | 说明 |
|---|---|---|
| `Content-Type` | `text/event-stream; charset=utf-8` | |
| `Cache-Control` | `no-cache, no-store, no-transform` | 防浏览器与反代改写/缓存 |
| `X-Accel-Buffering` | `no` | 让 nginx 类反代逐帧转发（反代自身仍需开 proxy_buffering off） |
| `Connection` | `keep-alive` | 仅 HTTP/1.1 加；HTTP/2 禁止该逐跳头 |

网关侧 cluster 已配 `AllowResponseBuffering = false`、`ActivityTimeout` 默认 1800s（`VivGateway:StreamActivityTimeoutSeconds`，对同一服务的所有路由生效）。

## 4. 线格式

帧写入（`VivSseWriter.WriteFrameAsync`）：`id:`（仅 >0 时）→ `event:` → 每行 `data:` → 空行；UTF-8 直出，非 ASCII 不转 `\uXXXX`（`UnsafeRelaxedJsonEscaping`）。

```
retry: 3000

id: 1
event: delta
data: {"code":0,"message":"ok","data":{"delta":"你好","seq":1},"traceId":"..."}

: hb

id: 2
event: done
data: {"code":0,"message":"done","data":null,"traceId":"..."}
```

| 事件（`VivSseEvents`） | 默认 code | data | 触发 |
|---|---|---|---|
| `delta` | 0 | `{ delta, seq }`（`seq` 与线上 `id` 一致） | `SendDeltaAsync` / `SendAsync(payload)` |
| `done` | 0 | 汇总（可空） | `CompleteAsync`，或 handler 正常返回后自动补 |
| `error` | -1 | 仅 `message` + `traceId` | `FailAsync` 或 handler 抛非取消异常 |
| `canceled` | -2 | 原因 | `CancelAsync`（服务端主动中止） |

控制帧：`retry: 3000`（可配 `RetryMilliseconds`，null 或 ≤0 不发）、空闲心跳 `: hb`（注释行，不触发 message 事件、不占 id）。

## 5. 会话生命周期（`VivSseSession` / `RunVivSseAsync`）

状态单向：`Open → (DONE | ERROR | CANCELED)`，终态一次性闸门，终态后再推帧返回 `false`、不抛异常。

1. 进入前检查 `RequestAborted`，已断开直接返回（不写头）。
2. 建联动 CTS：外部 `cancellationToken` + `httpContext.RequestAborted`。
3. 可选先写 `retry:`；启动心跳循环（`PeriodicTimer`，间隔 15s，仅在上次写入已空闲 ≥ 间隔时补心跳）；`Task.Run(生产逻辑)` 与写循环通过**有界 Channel** 解耦（容量 256，满则反压生产者）。
4. 写循环从 Channel 读帧写出；心跳与业务帧并发写响应体，全部经 `VivSseWriter` 的 `SemaphoreSlim` 串行化，每帧 `FlushAsync`。
5. 生产逻辑正常返回 → 自动 `CompleteAsync()`（若业务已调 `FailAsync` 等终态，这里是一次空操作）。
6. 生产逻辑抛异常：
   - `OperationCanceledException` → `Abort()`，不写终帧；
   - 其他异常 → `FailAsync`：优先 `ErrorMessageFactory`，否则 `RedactErrorDetails = true` 时只给 `服务端处理失败，请携带 traceId 反馈`，仅 Development（`VivSseOptions.CreateFor`）透出异常原文。
7. 收尾 `StopAsync`：取消心跳 → 等心跳退出 → `MarkClosed()`（置关闭位、取消会话 token、结束 Channel）→ 等生产者最多 `ShutdownGracePeriod`（默认 5s）→ 释放 writer/session。
8. 客户端断开：`RequestAborted` 触发链接 token → 读/写抛 `OperationCanceledException`/`IOException`/`ObjectDisposedException`，静默收场；业务侧通过 `session.CancellationToken` 感知并停止拉取下游。

## 6. 上下文与请求生命周期

- 身份水合走 HTTP 同一套：网关签名头 → `VivContextMiddleware`（`IVivContext`）；JWT 过期只在建连握手时校验一次，**流建立后不再复验**。
- 帧上的 `traceId` 由业务从 `IVivContext.TraceId` 传入（即网关/追踪中间件生成的同一个值），用于日志串联与错误反馈。
- SSE 请求的 Scoped 服务（`DbContext`、状态等）在整条流存活期间都不释放，长流要注意连接池/锁资源；后台任务不要抓取这些 Scoped 对象。
- 流结束时中间件正常走 `finally`：`VivContextMiddleware` 清 `IVivContext`、`RequestTrackMiddleware` 清 `VivCallContext`。
- 若流式过程中需要调下游 RPC 或发消息：RPC 拦截器照常取当前 `IVivContext` 签名（[rpc-flow.md](./rpc-flow.md)），消息信封照常盖 `TraceId` / `HolderId`。

## 7. 配置项（`VivSseOptions`）

| 项 | 默认 | 说明 |
|---|---|---|
| `HeartbeatInterval` | 15s | ≤0 关闭心跳 |
| `RetryMilliseconds` | 3000 | 下发给 EventSource 的重连间隔；null/≤0 不发 |
| `BufferCapacity` | 256 | 背压缓冲帧数，至少 1 |
| `RedactErrorDetails` | `true`（`CreateFor` 按环境） | 仅 Development 透出异常原文 |
| `ErrorMessageFactory` | null | 自定义可外泄错误文案 |
| `ShutdownGracePeriod` | 5s | 客户端断开后等业务收尾的宽限期 |
| `SerializerOptions` | Web 驼峰 + 非 ASCII 直出 | data 段 JSON 序列化 |

## 8. 常见坑

- **反代缓冲**：网关已关（`AllowResponseBuffering=false`），框架也写了 `X-Accel-Buffering: no`，但自建 nginx 的 `proxy_buffering` 仍需自己关，否则仍会攒包。
- **把错误当正文推**：业务错误请走 `FailAsync` / `error` 帧，避免客户端把「会话不存在」拼进气泡（Mobius 里 `chunk.IsError` 的显式分支就是为此）。
- **别再用统一信封解析响应**：SSE 响应体不是 `VivApiResult`，前端按 `event:` 分类处理。
- **写响应体不要绕过 `IVivSseSession`**：并发写 `Response.Body` 会与心跳/写循环冲突。

## 9. 相关文件

| 角色 | 文件 |
|---|---|
| 会话与入口 | `src/Banshee/Viv.Engine.Hosting/Sse/IVivSseSession.cs`、`VivSseSession.cs`、`VivSseExtensions.cs` |
| 帧与写器 | `src/Banshee/Viv.Engine.Hosting/Sse/VivSseFrame.cs`、`VivSseWriter.cs`、`VivSseEvents.cs` |
| 配置 | `src/Banshee/Viv.Engine.Hosting/Sse/VivSseOptions.cs` |
| 网关流式配置 | `src/Banshee/Viv.Engine.Gateway/VivGatewayRouteBuilder.cs`、`Options/VivGatewayOptions.cs` |
| 使用示例 | `src/Vivian/Viv.Mobius.Api/Controllers/ConversationsController.cs` |
| 测试 | `src/Test/Viv.Engine.Tests/VivSseStreamTests.cs` |
