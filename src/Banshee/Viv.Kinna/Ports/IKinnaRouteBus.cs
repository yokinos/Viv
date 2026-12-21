using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.Dispatch;

namespace Viv.Kinna.Ports
{
    /// <summary>
    /// 一次跨副本定向推送指令。载荷用 JSON 文本传：发送端序列化一次，接收端以 <c>JsonElement</c>
    /// 交给发送器（SignalR 与原生 WS 都会按原 JSON 序列化，不丢字段类型）。
    /// </summary>
    public sealed class KinnaRouteCommand
    {
        /// <summary>目标类型：用户（定向到目录里的所属实例）或组（广播给所有实例各自投本地组）</summary>
        public KinnaTargetKind TargetKind { get; set; }

        public long SubjectId { get; set; }

        /// <summary>用户目标时的目标用户 Id</summary>
        public long UserId { get; set; }

        /// <summary>组目标时的业务群 Id</summary>
        public long GroupId { get; set; }

        public string Method { get; set; } = string.Empty;

        /// <summary>已序列化的推送载荷 JSON（<c>null</c> 时为字面量 "null"）</summary>
        public string PayloadJson { get; set; } = "null";

        /// <summary>推送计划里的 Kind，只用于日志/指标标签，框架不解析</summary>
        public string PlanKind { get; set; } = string.Empty;

        /// <summary>是否剔除发起端连接（执行实例在本地连接表里按发送方 AppId/SubjectId/UserId 查）</summary>
        public bool SkipSenderClient { get; set; } = true;

        public long SenderAppId { get; set; }

        public long SenderSubjectId { get; set; }

        public long SenderUserId { get; set; }
    }

    /// <summary>
    /// 跨副本定向推送通道。与 <see cref="IKinnaKickBus{THub}"/> 一样是控制面端口，
    /// 框架不引 Redis，实现留在宿主。
    ///
    /// <para>语义：单播到目录里的目标实例，或广播给所有实例（组推送/兜底）。通道本身不持久化 ——
    /// 丢一条由客户端重连后的 <c>Resync</c> 从业务库补拉；不能让 Redis 的可用性成为连接准入前提。</para>
    /// </summary>
    public interface IKinnaRouteBus<THub> where THub : Hub
    {
        /// <summary>本实例标识。写进路由目录、作为单播频道名的一部分</summary>
        string InstanceId { get; }

        /// <summary>发给指定实例</summary>
        Task PublishToInstanceAsync(string instanceId, KinnaRouteCommand command, CancellationToken cancellationToken = default);

        /// <summary>广播给所有实例（含本机）</summary>
        Task PublishToAllAsync(KinnaRouteCommand command, CancellationToken cancellationToken = default);

        /// <summary>
        /// 订阅属于本实例的频道与广播频道，收到的指令交给 <paramref name="handler"/>。
        /// 实现必须保证同一实例的指令串行回调（Redis 接收线程并发回调时先入队、单读者处理）。
        /// </summary>
        IDisposable Subscribe(Func<KinnaRouteCommand, Task> handler);
    }
}
