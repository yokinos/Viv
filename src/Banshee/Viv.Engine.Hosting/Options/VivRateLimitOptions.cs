using System.Collections.Generic;

namespace Viv.Engine.Hosting.Options
{
    /// <summary>
    /// 限流维度：决定计数键里放什么值，也决定规则在管道哪一段生效。
    /// <list type="bullet">
    /// <item><c>Ip</c> / <c>Global</c> —— 认证前就能算，挡在 JWT 验签之前</item>
    /// <item><c>User</c> / <c>AppId</c> / <c>Tenant</c> —— 取自 JWT claims，只在认证后的那一段生效</item>
    /// <item><c>Custom</c> —— 取值交给网关宿主注册的 <see cref="RateLimit.IVivRateLimitDimensionProvider"/>，
    /// 同样在认证后生效；规则必须指定 <see cref="VivRateLimitRule.CustomDimension"/></item>
    /// </list>
    /// </summary>
    public enum VivRateLimitDimension
    {
        /// <summary>按客户端 IP（<c>UseForwardedHeaders</c> 之后的真实 IP）</summary>
        Ip,

        /// <summary>按登录用户（JWT 的 <c>sub</c> / NameIdentifier），匿名请求跳过该规则</summary>
        User,

        /// <summary>按客户端应用（JWT 的 <c>AppId</c>），匿名请求跳过该规则</summary>
        AppId,

        /// <summary>按租户/数据隔离标识（JWT 的 <c>SubjectId</c>），匿名请求跳过该规则</summary>
        Tenant,

        /// <summary>全网关一个桶（不分客户端）</summary>
        Global,

        /// <summary>自定义维度：由网关注册的 <see cref="RateLimit.IVivRateLimitDimensionProvider"/> 取值</summary>
        Custom
    }

    /// <summary>
    /// 一条限流规则。固定窗口计数，计数在 Redis 里（<c>IRateLimitCounter</c>），
    /// 所以多个网关副本共用一份配额。
    /// </summary>
    public class VivRateLimitRule
    {
        /// <summary>
        /// 规则名，必填且唯一（<c>default</c> 为 <see cref="VivRateLimitOptions.DefaultRule"/> 保留）。
        /// 进计数键：改阈值不换键，改规则名等于开一份新配额。
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 服务短名（如 <c>apex</c>），空 = 所有服务。
        /// 只匹配网关的 <c>/{短名}/api/**</c> 路由；文档、长连接路径不参与接口规则匹配。
        /// </summary>
        public string? Service { get; set; }

        /// <summary>
        /// 下游视角的路径模式（如 <c>/api/chat/send</c>），空 = 不限路径。
        /// 支持 <c>*</c>/<c>{param}</c> 匹配单段、<c>**</c> 匹配剩余任意段；不区分大小写。
        /// 模式只负责匹配，不参与计数键（否则 <c>/api/user/123</c> 和 <c>/api/user/456</c> 会各算一份配额）。
        /// </summary>
        public string? Path { get; set; }

        /// <summary>
        /// 限定 HTTP 方法（如 <c>POST</c>），空 = 不限方法。
        /// </summary>
        public List<string>? Methods { get; set; }

        /// <summary>计数维度，默认按 IP。</summary>
        public VivRateLimitDimension Dimension { get; set; } = VivRateLimitDimension.Ip;

        /// <summary>
        /// 自定义维度名，仅 <see cref="VivRateLimitDimension.Custom"/> 时必填，对应网关注册的
        /// <see cref="RateLimit.IVivRateLimitDimensionProvider.Name"/>（如 <c>device</c>）；
        /// 非 Custom 规则配置了它会当成配置错误忽略。
        /// </summary>
        public string? CustomDimension { get; set; }

        /// <summary>窗口内允许的请求数。<c>&lt;= 0</c> 表示该规则不限流。</summary>
        public int PermitLimit { get; set; } = 100;

        /// <summary>窗口长度（秒），配置为 0 或负数时按 1 秒处理。</summary>
        public int Window { get; set; } = 10;

        /// <summary>
        /// 超出配额后的排队长度，0 表示不排队、直接拒绝。
        /// 只在「Redis 不可用、退回本机计数」时生效；分布式计数侧不排队，超限直接 429。
        /// </summary>
        public int QueueLimit { get; set; }
    }

    /// <summary>
    /// 网关限流配置。结构见 <c>viv.ratelimit.json</c> 的 <c>CustomRateLimit</c> 节：
    /// <list type="bullet">
    /// <item><see cref="DefaultRule"/> —— 对所有请求生效的默认规则（没有匹配条件）</item>
    /// <item><see cref="Rules"/> —— 叠加在默认规则之上的具名规则；一次请求命中多条就各记各的，
    /// 任一条超限即 429（不会因为配了接口规则就丢掉默认规则）</item>
    /// </list>
    ///
    /// 曾经预留的分段/令牌桶参数（ReplenishmentPeriod、SegmentsPerWindow、TokenLimit 等）
    /// 从未被消费，已删除 —— 想换算法时再加，不要留一堆改了不起作用的旋钮。
    /// </summary>
    public class VivRateLimitOptions
    {
        /// <summary>
        /// viv.ratelimit.json 中限流配置的节名
        /// </summary>
        public const string CustomRateLimit = "CustomRateLimit";

        /// <summary>
        /// 默认规则：没有匹配条件、对所有请求生效。节点缺席时按 每 10 秒 100 次、本机排队 2 处理。
        /// </summary>
        public VivRateLimitRule DefaultRule { get; set; } = new() { QueueLimit = 2 };

        /// <summary>附加的具名规则（按 Service / Path / Methods 匹配），叠加在默认规则之上。</summary>
        public List<VivRateLimitRule> Rules { get; set; } = [];

        /// <summary>
        /// 按维度的白名单：命中只豁免对应维度的规则（不计数、不占配额），不跨维度生效。
        /// 节点缺席 = 没有白名单。
        /// </summary>
        public VivRateLimitWhitelist Whitelist { get; set; } = new();
    }

    /// <summary>
    /// 限流白名单（<c>viv.ratelimit.json</c> 的 <c>CustomRateLimit.Whitelist</c>）。
    /// <list type="bullet">
    /// <item><see cref="Ip"/> —— 单个 IP 或 CIDR（如 <c>10.0.0.0/8</c>），IPv4/IPv6 都可，匹配前会把 IPv4-mapped IPv6 还原</item>
    /// <item><see cref="AppId"/> —— JWT 的 <c>AppId</c> 原始值，精确匹配</item>
    /// <item><see cref="UserId"/> —— JWT 的 <c>sub</c> / NameIdentifier 原始值，精确匹配</item>
    /// <item><see cref="Tenant"/> —— JWT 的 <c>SubjectId</c> 原始值，精确匹配</item>
    /// </list>
    /// 语义是「按维度豁免」：IP 白名单只放行 <c>Dimension = ip</c> 的规则，用户白名单只放行 <c>Dimension = user</c> 的规则；
    /// 有些维度要等认证后才知道，跨维度的“一刀切全放行”在认证前的 IP 防刷段做不到也不安全。
    /// </summary>
    public class VivRateLimitWhitelist
    {
        public List<string> Ip { get; set; } = [];
        public List<string> AppId { get; set; } = [];
        public List<string> UserId { get; set; } = [];
        public List<string> Tenant { get; set; } = [];
    }
}
