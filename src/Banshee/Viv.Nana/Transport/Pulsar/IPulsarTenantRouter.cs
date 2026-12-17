namespace Viv.Nana.Transport.Pulsar
{
    /// <summary>
    /// 业务上下文 → Pulsar 物理命名空间（tenant + namespace）的映射抽象。
    ///
    /// 为什么需要它：业务租户与 Pulsar tenant 不是天然 1:1 —— 可以全部共用、按 namespace 隔离、
    /// 按 tenant 隔离、按 AppId 分，甚至按哈希分片。框架只约定输入（<see cref="PulsarRouteContext"/>）
    /// 与输出（<see cref="PulsarNamespaceRef"/>），策略完全可替换。
    ///
    /// 实现约束：Wolverine 的 <c>ListenToPulsarTopic</c> / <c>ToPulsarTopic</c> 收的是启动期写死的
    /// topic 字符串，所以路由必须是「启动期可枚举的目标集 + 运行时选目标」：
    /// <see cref="AllTargets"/> 列出本宿主会订阅/预注册的全部命名空间，
    /// <see cref="Resolve"/> 的返回值必须落在 <see cref="AllTargets"/> 内（启动期校验）。
    /// </summary>
    public interface IPulsarTenantRouter
    {
        /// <summary>
        /// 发布侧：按业务上下文决定写到哪个 tenant/namespace。
        /// </summary>
        PulsarNamespaceRef Resolve(PulsarRouteContext context);

        /// <summary>
        /// 启动期枚举：消费侧对每个目标建订阅，发布侧对每个目标预注册发送端点。
        /// 不能为空；元素必须是合法且去重的 <c>tenant/namespace</c>。
        /// </summary>
        IReadOnlyList<PulsarNamespaceRef> AllTargets { get; }
    }
}
