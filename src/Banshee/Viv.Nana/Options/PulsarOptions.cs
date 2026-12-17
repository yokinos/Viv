using Viv.Nana.Transport.Pulsar;

namespace Viv.Nana.Options
{
    /// <summary>
    /// Pulsar 连接与多租户映射配置（<see cref="NanaOptions.Provider"/> = Pulsar 时生效）。
    ///
    /// 业务租户 → Pulsar tenant/namespace 的映射由 <see cref="IPulsarTenantRouter"/> 负责，
    /// 本配置只放「兜底目标」和可选的静态规则；复杂策略用 <see cref="TenantRouter"/> 指向自定义实现。
    /// 映射粒度是 tenant + namespace 二元组，不是把业务 TenantId 硬绑到 Pulsar Tenant —— 三种常见形态都只是配置：
    /// 全部共用一个命名空间（不配 Routes）、按 namespace 隔离（同 Tenant 不同 Namespace）、按 tenant 隔离。
    /// </summary>
    public class PulsarOptions
    {
        /// <summary>Pulsar 服务地址，如 <c>pulsar://localhost:6650</c></summary>
        public string ServiceUrl { get; set; } = "pulsar://localhost:6650";

        /// <summary>
        /// Pulsar Admin HTTP 地址（如 <c>http://localhost:8080</c>），用于启动期校验路由目标命名空间是否存在。
        /// 为空 = 跳过启动期校验并记一条 Warning（Pulsar 不会自动建 namespace，运行期才会报 Namespace not found）。
        /// </summary>
        public string? AdminUrl { get; set; }

        /// <summary>兜底 Pulsar tenant（Routes 未命中时用它）</summary>
        public string Tenant { get; set; } = "public";

        /// <summary>兜底 Pulsar namespace（Routes 未命中时用它）</summary>
        public string Namespace { get; set; } = "default";

        /// <summary>可选 JWT 令牌（DotPulsar Token 认证）；为空不启用认证</summary>
        public string? AuthToken { get; set; }

        /// <summary>
        /// 自定义租户路由实现的类型名（全名或短名，实现 <see cref="IPulsarTenantRouter"/>，
        /// 构造需为 <c>(NanaOptions)</c> 或无参）。为空使用 <see cref="DefaultPulsarTenantRouter"/>。
        /// </summary>
        public string? TenantRouter { get; set; }

        /// <summary>
        /// 静态映射规则，按列表顺序先匹配先赢，都不命中回落到 <see cref="Tenant"/>/<see cref="Namespace"/>。
        /// </summary>
        public List<PulsarRouteOptions> Routes { get; set; } = [];
    }

    /// <summary>
    /// 一条静态租户映射规则：<see cref="AppId"/> 与 <see cref="SubjectId"/> 至少填一个；
    /// 两个都填时必须同时满足。
    /// </summary>
    public class PulsarRouteOptions
    {
        /// <summary>业务 AppId（为空不限制）</summary>
        public long? AppId { get; set; }

        /// <summary>业务主体 Id（TenantId / OrgId / CompanyId，语义由业务定；为空不限制）</summary>
        public long? SubjectId { get; set; }

        /// <summary>命中后写入的 Pulsar tenant</summary>
        public string Tenant { get; set; } = "public";

        /// <summary>命中后写入的 Pulsar namespace</summary>
        public string Namespace { get; set; } = "default";
    }
}
