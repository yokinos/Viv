using System;
using Viv.Engine.Hosting.Options;

namespace Viv.Engine.Hosting.RateLimit
{
    /// <summary>
    /// 在控制器或 Action 上声明一条限流规则。API 启动时框架自动扫描并生成规则清单
    /// （<c>GET /_viv/ratelimits</c>，由 <c>RunVivApi</c> 自动映射，无需手写），
    /// 网关会定期拉取并按来源服务盖章后合入限流规则。
    ///
    /// <para>
    /// 可以贴在方法上（只对那一个接口生效），也可以贴在控制器上（控制器下每个 Action 各生成一条：
    /// 规则名自动拼成 <c>{Name}-{actionName小写}</c>，所有 Action 共享同一套阈值配置，
    /// 但各自独立计数）。同一动作可叠多个特性（如一个按 IP、一个按用户）。
    /// </para>
    /// <para>
    /// 无法覆盖的非 Controller 端点（SignalR Hub、/docs、gRPC）以及“按天/按业务”的配额，
    /// 仍然写在网关的 <c>viv.ratelimit.json</c> 或在服务内实现，不要用这个特性。
    /// </para>
    /// </summary>
    /// <example>
    /// <code>
    /// // 显式规则名
    /// [VivRateLimit("chat-send-user", Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
    /// [HttpPost("send")]
    /// public Task&lt;...&gt; Send(...)
    ///
    /// // 省略规则名：自动生成 {controller}-{action}（网关拉取时再拼上服务短名 → herta.chat-send）
    /// [VivRateLimit(Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
    /// [HttpPost("send")]
    /// public Task&lt;...&gt; Send(...)
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public sealed class VivRateLimitAttribute : Attribute
    {
        public VivRateLimitAttribute(string? name = null)
        {
            Name = name;
        }

        /// <summary>
        /// 规则名，服务内必须唯一（字母、数字、-、_，长度 1~64）；网关会再拼上服务短名前缀
        /// （<c>apex-{Name}</c>），进 Redis 计数键。
        ///
        /// <para>
        /// 不填时自动生成 <c>{controller}-{action}-{序号}</c>（按同一动作上自动命名特性的声明顺序
        /// 从 1 递增；<c>{controller}</c> 是去掉 <c>Controller</c> 后缀的控制器名、<c>{action}</c> 是动作名，
        /// 统一转小写），网关盖章后最终规则名形如 <c>herta-chat-send-1</c>。
        /// 显式指定 Name 的不占序号；重载动作或同一动作多路由导致自动名重名时，请显式指定 Name。
        /// </para>
        /// </summary>
        public string? Name { get; }

        /// <summary>计数维度，默认按 IP。user / appId / tenant 在网关认证后按 claims 计数。</summary>
        public VivRateLimitDimension Dimension { get; set; } = VivRateLimitDimension.Ip;

        /// <summary>
        /// 自定义维度名，仅 <see cref="VivRateLimitDimension.Custom"/> 时必填，
        /// 对应网关宿主注册的 <see cref="IVivRateLimitDimensionProvider.Name"/>（如 <c>device</c>）。
        /// 非 Custom 时填写会在服务启动期报错。
        /// </summary>
        public string? CustomDimension { get; set; }

        /// <summary>窗口内允许的请求数；<c>&lt;= 0</c> 表示不限流。</summary>
        public int PermitLimit { get; set; } = 100;

        /// <summary>窗口长度（秒）。</summary>
        public int Window { get; set; } = 10;

        /// <summary>超出配额后的本机兜底排队长度（只在网关 Redis 不可用时生效）。</summary>
        public int QueueLimit { get; set; }

        /// <summary>
        /// 限定 HTTP 方法；不填则自动取动作自身的 HTTP 方法（如 <c>[HttpPost]</c> → <c>POST</c>）。
        /// </summary>
        public string[]? Methods { get; set; }
    }
}
