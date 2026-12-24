using Microsoft.AspNetCore.Http;
using System.Diagnostics;
using Viv.Contracts;
using Viv.Contracts.Abstractions.Enums;
using Viv.Delusion.Magic;
using Viv.Engine.Abstractions;
using Viv.Engine.Hosting.Power;
using Viv.Log;

namespace Viv.Engine.Hosting.Middleware
{
    /// <summary>
    /// [中间件] 请求追踪中间件。
    ///
    /// <para>
    /// traceId：<b>直接取当前 OTel span 的 TraceId</b>（32 位小写 hex）。与 span 树、OTel 日志是同一个值；
    /// 没有监听者 / 没有当前 span 时兜底生成同格式随机值，不退回 <c>IdMagic</c> 的十进制串 ——
    /// 同一个字段不能混用两种格式。网关一律剥掉客户端 <c>x-trace-id</c> 后写进转发请求头，下游优先复用上游值：
    /// 一个请求穿过 4 个服务仍是同一条链路。
    ///
    /// <para>
    /// 客户端若自带合法 W3C <c>traceparent</c>，AspNetCore instrumentation 会先把它当 server span 的父上下文，
    /// traceId 随之沿用（<c>x-trace-id</c> 头本身仍不认）。traceId 不带任何权限语义，只用于日志串联。
    /// </para>
    ///
    /// <para>
    /// holderId：下游验签通过且带 x-viv-holderid 才采用上游值；网关始终本进程生成（信任根）。
    /// </para>
    ///
    /// <para>
    /// <b>两者信任强度不同，是有意为之。</b>holderId 会进 <c>VivContextContent</c> 参与分布式锁持有者判定，
    /// 所以必须走 <c>x-request-token</c> 的 HMAC 验签；traceId 不带任何权限语义，只用于日志串联，
    /// 它不进上下文、不影响鉴权与数据过滤
    /// 全部验签失败，代价远大于收益。直连下游伪造 traceId 只能污染日志，而能直连下游的攻击者
    /// 本来就能伪造日志内容。
    /// </para>
    /// </summary>
    public class RequestTrackMiddleware
    {
        private readonly RequestDelegate _next;

        private readonly ILoggerContract? _logger;

        // 可选依赖：没配 LogOption（IsEnabled=false）的宿主不注册 ILoggerContract，中间件照样要能构造出来
        public RequestTrackMiddleware(RequestDelegate next, ILoggerContract? logger = null)
        {
            _next = next;
            _logger = logger;
        }

        /// <summary>
        /// Viv traceId 直接等于当前 OTel span 的 TraceId（32 位小写 hex），这样响应体 TraceId、x-trace-id 头、
        /// 日志字段、Outbox / 任务表列与 span 树全是同一个值，用它在 Jaeger / Tempo 里直接就能搜到整条链路。
        /// 没有监听者（没接 OTel）时兜底生成同格式随机值。
        /// </summary>
        private static string CurrentTraceId()
        {
            if (Activity.Current is { } activity && activity.TraceId != default)
            {
                return activity.TraceId.ToHexString();
            }

            return ActivityTraceId.CreateRandom().ToHexString();
        }

        public async Task InvokeAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            try
            {
                var isGateway = VivEngine.VivOptions?.EnvOption?.ServiceType == VivServiceType.Gateway;

                string traceId;
                if (isGateway)
                {
                    traceId = CurrentTraceId();
                    context.Request.Headers[VivRunDefine.VivTraceIdHeader] = traceId;
                }
                else
                {
                    // 下游优先复用上游写进来的值；没经过网关的（直连、Worker、定时任务）取当前 span 的 TraceId
                    var upstreamTraceId = context.Request.Headers[VivRunDefine.VivTraceIdHeader].FirstOrDefault();
                    traceId = string.IsNullOrEmpty(upstreamTraceId) ? CurrentTraceId() : upstreamTraceId;
                }

                // 网关是 holderId 信任根：先剥离客户端头再回填当前值，此处一律生成。
                // 下游 API 才验签采纳上游（含网关）签发的 x-viv-holderid。
                if (!isGateway && RequestTokenResolver.TryGetTrustedHolderId(context.Request.Headers, out var holderId))
                {
                    VivCallContext.SetHolderId(holderId);
                }
                else
                {
                    VivCallContext.GenerateHolderId();
                }

                // gRPC / MagicOnion 客户端拦截器在 Viv.Keke 里，够不到 HttpContext，
                // 只能靠这个静态访问器把 traceId 带进下游调用的 metadata
                VivCallContext.SetTraceId(traceId);

                context.TraceIdentifier = traceId;
                context.Items[VivRunDefine.ContextTraceId] = traceId;
                context.Response.Headers[VivRunDefine.VivTraceIdHeader] = traceId;

                // 把 Viv traceId 挂到当前请求的 OTel span 上：Aspire / Jaeger 里用响应体里的这个值也能搜到请求
                Activity.Current?.SetTag("viv.trace_id", traceId);

                using (Serilog.Context.LogContext.PushProperty(VivRunDefine.ContextTraceId, traceId))
                {
                    var started = Stopwatch.GetTimestamp();
                    try
                    {
                        await _next(context).ConfigureAwait(false);
                    }
                    finally
                    {
                        _logger?.Info("HTTP {Method} {Path} -> {Status} {Elapsed}ms",
                            context.Request.Method,
                            context.Request.Path.Value ?? string.Empty,
                            context.Response.StatusCode,
                            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    }
                }
            }
            finally
            {
                // traceId 与 holderId 一起清：AsyncLocal 留着值会让线程池上的下一个请求继承
                VivCallContext.Clear();
            }
        }
    }
}
