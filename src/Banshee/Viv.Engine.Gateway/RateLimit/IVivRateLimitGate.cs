using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 自定义放行判定（极限场景的兜底扩展）。框架只提供接口、不带默认实现；
    /// 网关宿主按需注册（<c>builder.Services.AddSingleton&lt;IVivRateLimitGate, Xxx&gt;()</c>），
    /// 认证后阶段在内置规则全部通过之后、转发之前逐个调用。
    ///
    /// 只能「否决」：返回 <see cref="VivRateLimitVerdict.Allow"/> 仍继续走内置规则与后续实现；
    /// 想绕过内置配额用白名单 / Custom 维度。第一个返回 <see cref="VivRateLimitVerdict.Deny"/>
    /// 的实现直接短路回 429，后面的实现不再调用。
    /// 实现抛异常或超时按放行处理并告警（不告警重复刷屏），实现方自行保证尽快返回。
    /// </summary>
    public interface IVivRateLimitGate
    {
        /// <summary>名字，只用于告警/排障日志</summary>
        string Name => GetType().Name;

        /// <summary>返回是否放行；Throws/超时按放行处理</summary>
        ValueTask<VivRateLimitVerdict> CheckAsync(HttpContext context, CancellationToken cancellationToken);
    }

    /// <summary>自定义判定的结论</summary>
    public readonly record struct VivRateLimitVerdict(bool Allowed, int RetryAfterSeconds = 0)
    {
        /// <summary>放行（继续走内置规则与后续实现）</summary>
        public static VivRateLimitVerdict Allow => new(true);

        /// <summary>拒绝：网关回 429 并带 <c>Retry-After</c>，至少 1 秒</summary>
        public static VivRateLimitVerdict Deny(int retryAfterSeconds = 1) => new(false, Math.Max(1, retryAfterSeconds));
    }
}
