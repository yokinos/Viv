using Microsoft.AspNetCore.SignalR;
using Viv.Contracts.Abstractions.Models;
using Viv.Kinna.Contracts;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 连接生命周期和协议应答。Hub 依赖 Context，带不了单测，所以逻辑放这里，
    /// Hub 里只留身份解析和转发。
    ///
    /// <typeparamref name="THub"/> 区分模块，一个进程装几个 Hub 就有几套协调器。
    /// </summary>
    public interface IKinnaConnectionCoordinator<THub> where THub : Hub
    {
        /// <summary>
        /// 登记连接并加入所属群组。身份缺 AppId/SubjectId/UserId 时返回 null。
        /// </summary>
        /// <param name="connectionId">连接 Id</param>
        /// <param name="identity">已验签的身份</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <param name="onRegistered">
        /// 登记成功、但**尚未加组**时的回调，用来发握手帧（Connected）。
        /// 加组一完成，群推送就可能到达这条连接；等本方法返回再发握手帧，
        /// 客户端会先收到业务帧再收到 Connected。SignalR 传 <c>Clients.Caller.SendAsync</c>，
        /// 原生端点传 <c>registry.Send</c>。
        /// </param>
        Task<KinnaConnected?> RegisterAsync(
            string connectionId,
            VivContextContent identity,
            CancellationToken cancellationToken = default,
            Func<KinnaConnected, Task>? onRegistered = null);

        Task UnregisterAsync(string connectionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 心跳，顺带续租。
        /// </summary>
        Task<KinnaPong> PingAsync(string connectionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 投递确认：记录客户端已收到的消息。返回值区分「已记录 / 被限流 / 连接未知 / 落库失败」，
        /// 客户端据此决定要不要重报——只回一个水位的话，这四种情况没法区分。
        /// </summary>
        Task<KinnaAckResult> AckAsync(string connectionId, IReadOnlyList<long> messageIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// 重连对齐：用已确认水位判断客户端要不要补拉。和其它上行指令共用配额，
        /// 被挡下时返回 <see cref="KinnaResyncResult.Throttled"/>。
        /// </summary>
        Task<KinnaResyncResult> ResyncAsync(string connectionId, long? lastMessageId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 先移出连接表，再下发软踢。
        /// </summary>
        Task KickAsync(string connectionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 踢掉某个用户的全部连接。
        /// </summary>
        Task KickUserAsync(long subjectId, long userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 只踢某个用户在某一个客户端上的连接（其它端不受影响）。
        ///
        /// 和 <see cref="KickUserAsync"/> 的区别只在索引：这个走「租户 + 用户 + 客户端」，
        /// 用于某一端 token 泄露、某一端版本有问题要强制重新登录。
        /// </summary>
        Task KickClientAsync(long appId, long subjectId, long userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 只踢本副本上该租户的连接，集群范围要另外走广播。
        /// </summary>
        Task KickSubjectAsync(long subjectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 踢掉本副本上某个客户端的**全部**连接——不分租户、不分用户。
        ///
        /// 用于「某一端整体强制重登」：客户端版本有 bug 要下架、某个端的安全事故。
        /// 和 <see cref="KickClientAsync"/> 的差别是它不收用户：那个是「某人在某端」，
        /// 这个是「这个端的所有人」。真实场景里一个 AppId 往往服务多个租户，
        /// 所以这里刻意不带租户——只踢某个租户的那一端，调用方自己按租户筛，或者用
        /// <see cref="KickClientEverywhereAsync"/> 的用户粒度。
        /// </summary>
        Task KickAppAsync(long appId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 顶号用：只踢本副本上**比给定连接更旧**的同客户端连接。
        ///
        /// 和 <see cref="KickClientAsync"/> 的差别就在「更旧」这个限定：新连接进来时，
        /// 别的副本手上那条可能是该被顶掉的旧连接，也可能是几乎同时上来的另一条新连接——
        /// 全踢会让两条新连接互相踢掉。判定用 <c>(建立时间, 连接 Id)</c> 全序，见
        /// <see cref="IKinnaConnectionPool.GetOlderConnections"/>。
        /// </summary>
        /// <param name="appId">客户端。顶号只作用于同一端，别的端不受影响</param>
        /// <param name="subjectId">租户</param>
        /// <param name="userId">用户</param>
        /// <param name="establishedAt">那条新连接的建立时间</param>
        /// <param name="connectionId">那条新连接的 Id</param>
        /// <param name="cancellationToken">取消令牌</param>
        Task KickOlderClientsAsync(
            long appId,
            long subjectId,
            long userId,
            DateTimeOffset establishedAt,
            string connectionId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 踢掉某个用户的全部连接，**所有副本**都生效。本机立刻踢，其余副本靠广播。
        ///
        /// 覆盖该用户的所有客户端（PC + 小程序 + …）。只想踢某一端用
        /// <see cref="KickClientEverywhereAsync"/>。
        ///
        /// 没注册 <see cref="Ports.IKinnaKickBus{THub}"/> 时退化成只踢本机——
        /// 封号的调用方不需要判断部署形态。
        /// </summary>
        /// <param name="subjectId">租户</param>
        /// <param name="userId">用户</param>
        /// <param name="reason">只进日志，便于追溯是谁触发的</param>
        /// <param name="cancellationToken">取消令牌</param>
        Task KickUserEverywhereAsync(
            long subjectId,
            long userId,
            string? reason = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 只踢某个用户在某一个客户端上的连接，**所有副本**都生效。
        ///
        /// 某一端 token 泄露、某一端版本有问题要强制重新登录时用；
        /// 同一用户其它客户端照常在线。封号请用 <see cref="KickUserEverywhereAsync"/>。
        /// </summary>
        /// <param name="appId">客户端。两端并存时 AppId 必须不同，否则区分不开</param>
        /// <param name="subjectId">租户</param>
        /// <param name="userId">用户</param>
        /// <param name="reason">只进日志</param>
        /// <param name="cancellationToken">取消令牌</param>
        Task KickClientEverywhereAsync(
            long appId,
            long subjectId,
            long userId,
            string? reason = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 踢掉某个租户下的全部连接，**所有副本**都生效。
        /// </summary>
        /// <param name="subjectId">租户</param>
        /// <param name="reason">只进日志</param>
        /// <param name="cancellationToken">取消令牌</param>
        Task KickSubjectEverywhereAsync(
            long subjectId,
            string? reason = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 踢掉某个客户端的全部连接，**所有副本**都生效——不分租户、不分用户。
        ///
        /// 强制某一端升级 / 下线时用（客户端版本有 bug、某端凭证体系出问题）。
        /// 广播走的指令里 <c>SubjectId</c> 是 0，订阅端靠「AppId 有值且租户为空」认出这种粒度；
        /// 这也是唯一允许不带租户的踢人指令，其余粒度缺租户一律当脏消息丢掉。
        ///
        /// 影响面是全租户的这一端，用之前想清楚：没注册 <see cref="Ports.IKinnaKickBus{THub}"/>
        /// 时退化成只踢本机，和 <see cref="KickAppAsync"/> 等价。
        /// </summary>
        /// <param name="appId">客户端</param>
        /// <param name="reason">只进日志，便于追溯是谁触发的</param>
        /// <param name="cancellationToken">取消令牌</param>
        Task KickAppEverywhereAsync(
            long appId,
            string? reason = null,
            CancellationToken cancellationToken = default);
    }
}
