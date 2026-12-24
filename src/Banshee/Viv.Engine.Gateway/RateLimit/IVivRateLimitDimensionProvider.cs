using Microsoft.AspNetCore.Http;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 自定义限流维度的取值器。网关宿主注册实现（<c>builder.Services.AddSingleton&lt;IVivRateLimitDimensionProvider, Xxx&gt;()</c>），
    /// 规则里 <c>Dimension = custom</c> + <c>CustomDimension = {Name}</c> 时按名字匹配。
    ///
    /// 只负责回答「这次请求在这个维度下的计数键值是什么」：固定窗口计数、Redis 共享配额、
    /// 多规则叠加与降级仍由 <c>DistributedRateLimitMiddleware</c> 统一处理，插件不能绕过限流。
    /// 自定义维度在认证后执行（claims / HttpContext 已就绪）。
    /// </summary>
    public interface IVivRateLimitDimensionProvider
    {
        /// <summary>
        /// 维度名（字母、数字、-、_，不区分大小写），与规则 / 特性里的 <c>CustomDimension</c> 对应。
        /// </summary>
        string Name { get; }

        /// <summary>
        /// 返回该请求在此维度下的分区值（会原样进 Redis 计数键，由实现方负责归一化）。
        /// 返回 <c>null</c> / 空白表示该规则对本次请求不生效（跳过，不拒绝）。
        /// 实现应保持轻量、无阻塞 IO；抛异常时按「取不到值」处理并告警（只告警一次）。
        /// </summary>
        string? ResolveDimensionValue(HttpContext context);
    }
}
