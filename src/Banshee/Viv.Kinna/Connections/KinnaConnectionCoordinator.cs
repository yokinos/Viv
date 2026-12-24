using Microsoft.AspNetCore.SignalR;
using Viv.Contracts.Abstractions.Models;
using Viv.Kinna.Contracts;
using Viv.Kinna.Metrics;
using Viv.Kinna.Ports;
using Viv.Log;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 连接生命周期实现：写连接表、续租、加组，都是本地操作。
    /// 跨副本的动作（消息广播、成员变更）不在这里。
    /// </summary>
    public sealed class KinnaConnectionCoordinator<THub> : IKinnaConnectionCoordinator<THub> where THub : Hub
    {
        private readonly IKinnaSession<THub> _session;
        private readonly IKinnaGroupSource<THub>? _groups;
        private readonly IKinnaPresenceSink<THub> _presence;
        private readonly IKinnaDeliveryStore<THub> _delivery;
        private readonly KinnaUplinkLimiter<THub>? _limiter;
        private readonly IKinnaKickBus<THub>? _kickBus;
        private readonly IKinnaRouteDirectory<THub>? _routeDirectory;
        private readonly IKinnaRouteBus<THub>? _routeBus;
        private readonly KinnaRegistrationGate<THub> _gate;
        private readonly ILoggerContract _logger;
        private readonly TimeSpan _leaseTtl;

        /// <summary>路由目录 TTL：比连接租约多一倍，心跳（Ping）会续期；实例崩溃靠 TTL 过期兜底</summary>
        private readonly TimeSpan _routeTtl;
        private readonly TimeProvider _time;

        public KinnaConnectionCoordinator(
            IKinnaSession<THub> session,
            ILoggerContract logger,
            IKinnaGroupSource<THub>? groups = null,
            IKinnaPresenceSink<THub>? presence = null,
            IKinnaDeliveryStore<THub>? delivery = null,
            KinnaUplinkLimiter<THub>? limiter = null,
            TimeProvider? timeProvider = null,
            IKinnaKickBus<THub>? kickBus = null,
            KinnaRegistrationGate<THub>? registrationGate = null,
            IKinnaRouteDirectory<THub>? routeDirectory = null,
            IKinnaRouteBus<THub>? routeBus = null)
        {
            _session = session;
            _logger = logger;
            _groups = groups;
            _presence = presence ?? NoopKinnaPresenceSink<THub>.Instance;
            _delivery = delivery ?? NoopKinnaDeliveryStore<THub>.Instance;
            _limiter = limiter;
            _time = timeProvider ?? TimeProvider.System;
            _kickBus = kickBus;
            _routeDirectory = routeDirectory;
            _routeBus = routeBus;
            _gate = registrationGate ?? new KinnaRegistrationGate<THub>();
            _leaseTtl = TimeSpan.FromSeconds(Math.Max(1, session.Options.EntryTtlSeconds));
            _routeTtl = TimeSpan.FromTicks(_leaseTtl.Ticks * 2);
        }

        public async Task<KinnaConnected?> RegisterAsync(
            string connectionId,
            VivContextContent identity,
            CancellationToken cancellationToken = default,
            Func<KinnaConnected, Task>? onRegistered = null)
        {
            if (identity.SubjectId <= 0 || identity.UserId <= 0)
                return null;

            var key = new KinnaConnectionKey(identity.AppId, identity.SubjectId, identity.UserId);
            DateTimeOffset establishedAt;
            List<KinnaConnectionInfo> replaced = [];

            // 「查旧连接」和「登记新连接」必须在同一段临界区里。分开的话，同一客户端的
            // 两条连接并发注册会互相看不见对方：两边都查到空、都成功 Add。之后各自广播的
            // 顶号指令又会被本副本的订阅端按 Origin==自己 跳过，于是同一 AppId 留下两条
            // 连接——重复收消息，和 SingleConnectionPerApp 的语义不符。
            //
            // 临界区里只放内存操作。软踢要走一次传输（SignalR 甚至要过背板），持锁等它会把
            // 同条带上其它客户端的注册一起拖住；连接摘表之后推送已经到不了它，
            // 晚一步发帧只是让客户端晚一点知道「你被顶了」
            await _gate.WaitAsync(key, cancellationToken).ConfigureAwait(false);

            try
            {
                // 同一个客户端只留一条连接：新连接顶掉旧的，否则重装/重连会留下幽灵连接，
                // 推送时同一条消息会被发到已经死掉的连接上
                if (_session.Options.SingleConnectionPerApp)
                {
                    replaced = DetachExisting(identity, connectionId);
                }

                // 登记时间从连接表拿，别在这里另取一次时钟：广播出去的那个值必须和表里记的一致，
                // 否则两个副本对「谁更旧」的判断会不一致
                establishedAt = _session.Pool.Add(connectionId, identity.AppId, identity.SubjectId, identity.UserId);
            }
            finally
            {
                _gate.Release(key);
            }

            // 路由目录先于其它收尾写：后面的 Terminate 要等超时，目录没写会让这段时间的推送找不到人
            await SyncRouteOwnerAsync(identity, cancellationToken).ConfigureAwait(false);

            foreach (var info in replaced)
            {
                await FinishReplacedAsync(info, cancellationToken).ConfigureAwait(false);
            }

            // 上面只踢得掉「本副本上」的旧连接。旧连接在别的副本上时，那边不知道自己已经过时，
            // 推送会照着它那条连接发，用户就收到两份。所以这里补一条广播。
            //
            // 只广播、不调 KickClientEverywhereAsync：那个方法内部是「先踢本机、再广播」，
            // 踢本机时不排除自己这条，刚登记进来就会被自己一脚踢掉；
            // 而本机那一步上面已经做过了（还是精确踢的，特意跳过了自己）。
            if (_session.Options.SingleConnectionPerApp && _kickBus != null)
            {
                await PublishKickAsync(
                    new KinnaKickCommand
                    {
                        AppId = identity.AppId,
                        SubjectId = identity.SubjectId,
                        UserId = identity.UserId,
                        EstablishedAt = establishedAt,
                        ConnectionId = connectionId,
                        Reason = "顶号"
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            await PresenceSafelyAsync(
                    () => _presence.OnlineAsync(identity.SubjectId, identity.UserId), "online", cancellationToken)
                .ConfigureAwait(false);

            var connected = new KinnaConnected
            {
                ConnectionId = connectionId,
                ServerTime = _time.GetUtcNow()
            };

            // 握手帧必须在加组之前发出去：加组一完成，群推送就可能到达这条连接，
            // 晚发的 Connected 会排在业务帧后面，客户端拿到的第一帧就不是握手回执了
            if (onRegistered != null)
            {
                await onRegistered(connected).ConfigureAwait(false);
            }

            // 组是本进程的，所以只有持有这条连接的副本需要加组
            if (_groups != null)
            {
                await SubscribeAsync(connectionId, identity, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _logger.Debug($"未注册 IKinnaGroupSource<{_session.Hub}>，本实例不投递群消息");
            }

            return connected;
        }

        /// <summary>
        /// 查群并加组。失败只丢群消息，不丢连接——连接此时已经登记好了，
        /// 单聊和按人推送都还正常；把异常抛出去等于让群服务决定 IM 能不能连上。
        /// </summary>
        private async Task SubscribeAsync(string connectionId, VivContextContent identity, CancellationToken cancellationToken)
        {
            try
            {
                var groupIds = await _groups!
                    .GetUserGroupIdsAsync(identity.SubjectId, identity.UserId, cancellationToken)
                    .ConfigureAwait(false);

                foreach (var groupId in groupIds)
                {
                    await _session.Sender
                        .AddToGroupAsync(connectionId, _session.Keys.GroupName(identity.SubjectId, groupId), cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 连接已经中止，交给端点/Hub 的收尾路径注销
                throw;
            }
            catch (Exception ex)
            {
                KinnaMetrics.RecordGroupSubscriptionFailed(_session.Hub);
                _logger.Warning(
                    $"[{_session.Hub}] 查询群成员失败，本次不加组: subject={identity.SubjectId} user={identity.UserId} {ex.Message}");
            }
        }

        public async Task UnregisterAsync(string connectionId, CancellationToken cancellationToken = default)
        {
            // 先摘限流窗口再判连接是否还在：连接早被清扫或别的副本踢掉时 Pool.Remove 会返回 null，
            // 那个分支以前直接 return，窗口就留在表里没人回收
            _limiter?.Release(connectionId);

            // 摘除和取身份是一步。分两步的话，中间被清扫抢走就会两边各扣一次在线态
            var info = _session.Pool.Remove(connectionId);
            if (info == null) return;

            await PresenceSafelyAsync(
                    () => _presence.OfflineAsync(info.Value.SubjectId, info.Value.UserId), "offline", cancellationToken)
                .ConfigureAwait(false);

            await ReleaseRouteOwnerAsync(info.Value.SubjectId, info.Value.UserId, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 把该客户端在本副本上的旧连接摘表，返回摘到的身份交给调用方去收尾。
        /// 调用方必须持有注册闸门 —— 判重和摘除要在一起，中间插进另一次注册就白判了。
        /// </summary>
        private List<KinnaConnectionInfo> DetachExisting(VivContextContent identity, string connectionId)
        {
            var existing = _session.Pool.GetConnectionIds(identity.AppId, identity.SubjectId, identity.UserId);
            if (existing.Count == 0)
            {
                return [];
            }

            var detached = new List<KinnaConnectionInfo>(existing.Count);

            foreach (var oldConnectionId in existing)
            {
                if (oldConnectionId == connectionId) continue;

                // 摘不到说明它已经被清扫或别的副本踢掉了，不用再收尾
                var info = _session.Pool.Remove(oldConnectionId);
                if (info == null) continue;

                _limiter?.Release(oldConnectionId);
                detached.Add(info.Value);
            }

            return detached;
        }

        /// <summary>顶号收尾：扣在线态，再让旧连接断开（原生发完软踢帧就硬断）。</summary>
        private async Task FinishReplacedAsync(KinnaConnectionInfo info, CancellationToken cancellationToken)
        {
            _logger.Info($"同一客户端重复登录，踢掉旧连接: {info.ConnectionId} app={info.AppId}");

            await PresenceSafelyAsync(
                    () => _presence.OfflineAsync(info.SubjectId, info.UserId), "offline", cancellationToken)
                .ConfigureAwait(false);

            // 走 Terminate：原生连接发完软踢帧就硬断，否则旧连接会一直挂在那儿收不到消息
            await TerminateSafelyAsync(info.ConnectionId, cancellationToken).ConfigureAwait(false);
        }

        public async Task<KinnaPong> PingAsync(string connectionId, CancellationToken cancellationToken = default)
        {
            var now = _time.GetUtcNow();

            // 被限流就不续租：客户端下一个窗口再 Ping 一次就恢复了，没必要在这里阻塞或抛错。
            // 心跳走独立的一档配额，不会被刷屏的 Ack 挤掉
            if (!AcquireUplink(connectionId, KinnaUplinkChannel.Heartbeat, out _))
            {
                KinnaMetrics.RecordUplinkThrottled(_session.Hub, "Ping");

                // 没 Touch 就不能回「now + ttl」：客户端会按它安排下一次心跳，而表里的倒计时
                // 一秒都没停，实际可能马上就被清扫。回表里那个真实的到期时间
                var throttled = _session.Pool.TryGet(connectionId);
                if (throttled is null)
                {
                    // 表里已经没有了：这时候最该告诉客户端的是「你不算数了」，让它重连
                    return new KinnaPong { ServerTime = now, LeaseExpiresAt = now, Alive = false };
                }

                return new KinnaPong
                {
                    ServerTime = now,
                    LeaseExpiresAt = throttled.Value.LastSeen is { } seen ? seen + _leaseTtl : now
                };
            }

            var info = _session.Pool.TryGet(connectionId);
            if (info == null)
            {
                // 表里已经没有这条连接（超租约被清扫、被别的副本踢掉）。
                // 以前这里照常回一个 now + ttl 的租约，客户端以为还活着，实际已经收不到任何消息——
                // 现在明确告诉它「这条不算数」，端点收到后会直接关掉 socket，客户端重连重新登记。
                return new KinnaPong { ServerTime = now, LeaseExpiresAt = now, Alive = false };
            }

            _session.Pool.Touch(connectionId);
            await PresenceSafelyAsync(
                    () => _presence.RenewAsync(info.Value.SubjectId, info.Value.UserId), "renew", cancellationToken)
                .ConfigureAwait(false);
            await RenewRouteOwnerAsync(info.Value.SubjectId, info.Value.UserId, cancellationToken).ConfigureAwait(false);

            return new KinnaPong
            {
                ServerTime = now,
                LeaseExpiresAt = now + _leaseTtl
            };
        }

        public async Task<KinnaAckResult> AckAsync(string connectionId, IReadOnlyList<long> messageIds, CancellationToken cancellationToken = default)
        {
            if (!AcquireUplink(connectionId, KinnaUplinkChannel.Command, out var ackRetryAfterMs))
            {
                // 丢一次确认不会丢消息：客户端看到 Throttled 稍后重报，或者由 Resync 触发补拉。
                // 回执里带上窗口剩余时间，客户端才知道「稍后」是多久
                KinnaMetrics.RecordUplinkThrottled(_session.Hub, "Ack");
                return new KinnaAckResult
                {
                    Status = KinnaAckStatus.Throttled,
                    RetryAfterMs = ackRetryAfterMs
                };
            }

            // 身份从连接表拿：客户端不能自己报 userId，否则可以替别人确认
            var info = _session.Pool.TryGet(connectionId);
            if (info == null)
            {
                _logger.Debug($"投递确认来自未知连接，已忽略: {connectionId}");
                return new KinnaAckResult { Status = KinnaAckStatus.UnknownConnection };
            }

            try
            {
                var watermark = await _delivery
                    .AckAsync(info.Value.SubjectId, info.Value.UserId, messageIds, cancellationToken)
                    .ConfigureAwait(false);

                return new KinnaAckResult { Status = KinnaAckStatus.Accepted, Watermark = watermark };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 不往外抛：抛出去在 SignalR 里只是一次调用异常，客户端拿不到「该重报」这个信号；
                // 而归到 Failed 后客户端下一轮补报，消息照样对齐
                KinnaMetrics.RecordAckFailed(_session.Hub);
                _logger.Error($"[{_session.Hub}] 记录投递确认失败: connection={connectionId}", ex);
                return new KinnaAckResult { Status = KinnaAckStatus.Failed };
            }
        }

        public async Task<KinnaResyncResult> ResyncAsync(string connectionId, long? lastMessageId, CancellationToken cancellationToken = default)
        {
            var now = _time.GetUtcNow();

            // Resync 是上行里最贵的一条：一次存储读，客户端拿到结果后往往还跟一次 HTTP 补拉。
            // 重连风暴时恰恰是它最先被打爆，所以和其它上行指令共用同一份配额
            if (!AcquireUplink(connectionId, KinnaUplinkChannel.Command, out var resyncRetryAfterMs))
            {
                KinnaMetrics.RecordUplinkThrottled(_session.Hub, "Resync");

                // 明确告诉客户端「这次什么都没查」，并且不给补拉信号：
                // 否则客户端会立刻去打 HTTP，把压力原地转给数据库
                return new KinnaResyncResult
                {
                    Throttled = true,
                    NeedBackfill = false,
                    RetryAfterMs = resyncRetryAfterMs,
                    ServerTime = now
                };
            }

            var info = _session.Pool.TryGet(connectionId);
            var state = KinnaDeliveryState.Empty;

            if (info != null)
            {
                try
                {
                    state = await _delivery
                        .GetDeliveredAsync(info.Value.SubjectId, info.Value.UserId, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // 和 Ack 同一个理由：抛出去在原生端点那条路上没有 catch-all，101 之后只能 abort，
                    // 客户端看到的是「毫无解释的断线」。读不到水位就退化成空状态 —— 下面会算出
                    // NeedBackfill = true，增量拉取是幂等的，多拉一次比漏消息便宜。
                    KinnaMetrics.RecordResyncFailed(_session.Hub);
                    _logger.Warning(
                        $"[{_session.Hub}] 读取投递水位失败，按需要补拉处理: connection={connectionId} {ex.Message}");

                    state = KinnaDeliveryState.Empty;
                }
            }

            // 服务端记录的水位比客户端持有的还大，说明客户端可能漏了；没有水位就按「需要补拉」处理，
            // 增量拉取是幂等的，多拉一次比漏消息便宜
            var needBackfill = lastMessageId is null || state.Watermark is null || state.Watermark > lastMessageId;

            return new KinnaResyncResult
            {
                LastDeliveredMessageId = state.Watermark,
                DeliveredMessageIds = [.. state.MessageIds],
                NeedBackfill = needBackfill,
                ServerTime = now
            };
        }

        public async Task KickAsync(string connectionId, CancellationToken cancellationToken = default)
        {
            // 和清扫同一条路：先摘表再扣在线态，最后软踢。
            // OnDisconnected 随后 Unregister 时表里已经没有这条，不会再扣一次。
            var info = _session.Pool.Remove(connectionId);
            if (info != null)
            {
                _limiter?.Release(connectionId);
                await PresenceSafelyAsync(() => _presence.OfflineAsync(info.Value.SubjectId, info.Value.UserId), "offline")
                    .ConfigureAwait(false);
            }

            // 即使表里没有也要断：可能是只在传输层登记过的连接，不硬断就再也回收不了
            await TerminateSafelyAsync(connectionId, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 发软踢帧（原生连接排一个关闭帧再硬断，SignalR 只是发一帧）。
        ///
        /// 失败只记日志和指标，不往上抛：连接已经从连接表摘掉了，推送再也到不了它，
        /// 剩下的收尾由端点关闭或租约过期兜底。这和广播失败的处理是同一个取舍——
        /// 让一次发送异常中断整批踢人（甚至让新连接登记失败），代价比漏踢一条大得多。
        /// 唯一的例外是调用方自己取消了，那不是失败。
        /// </summary>
        private async Task TerminateSafelyAsync(string connectionId, CancellationToken cancellationToken)
        {
            try
            {
                await _session.Sender
                    .TerminateConnectionAsync(connectionId, KinnaClientMethods.ForceDisconnect, [], cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                KinnaMetrics.RecordKickFailed(_session.Hub);
                _logger.Warning(
                    $"[{_session.Hub}] 软踢下发失败，已从连接表摘除: {connectionId} {ex.Message}");
            }
        }

        public async Task KickUserAsync(long subjectId, long userId, CancellationToken cancellationToken = default)
        {
            var ids = _session.Pool.GetConnectionIds(subjectId, userId);
            foreach (var id in ids)
            {
                await KickAsync(id, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task KickClientAsync(
            long appId,
            long subjectId,
            long userId,
            CancellationToken cancellationToken = default)
        {
            // 走三级索引：只要这一端，另一端的人还得继续收消息
            var ids = _session.Pool.GetConnectionIds(appId, subjectId, userId);
            foreach (var id in ids)
            {
                await KickAsync(id, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task KickSubjectAsync(long subjectId, CancellationToken cancellationToken = default)
        {
            var connections = _session.Pool.GetConnections(subjectId);
            foreach (var connection in connections)
            {
                await KickAsync(connection.ConnectionId, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// 踢掉本副本上某个客户端的全部连接，不分租户也不分用户。
        ///
        /// 一次遍历把 Id 全拿到再逐个踢：边遍历边踢的话，<see cref="KickAsync"/> 内部的
        /// <c>Remove</c> 会同时改 <c>_connectionLookup</c>，等于在遍历一个正在被自己改的字典。
        /// ConcurrentDictionary 本身不会抛，但遍历结果没有意义。
        /// </summary>
        public async Task KickAppAsync(long appId, CancellationToken cancellationToken = default)
        {
            if (appId <= 0) return;

            var connectionIds = _session.Pool.GetConnectionIdsByApp(appId);
            if (connectionIds.Count > 0)
            {
                _logger.Info($"[{_session.Hub}] 按客户端踢人：app={appId} 本副本 {connectionIds.Count} 条连接");
            }

            foreach (var connectionId in connectionIds)
            {
                await KickAsync(connectionId, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task KickOlderClientsAsync(
            long appId,
            long subjectId,
            long userId,
            DateTimeOffset establishedAt,
            string connectionId,
            CancellationToken cancellationToken = default)
        {
            var older = _session.Pool.GetOlderConnections(appId, subjectId, userId, establishedAt, connectionId);
            if (older.Count == 0) return;

            _logger.Info(
                $"[{_session.Hub}] 顶号：踢掉 {older.Count} 条更旧的连接 app={appId} subject={subjectId} " +
                $"user={userId} 新连接={connectionId} 建立于 {establishedAt:O}");

            foreach (var info in older)
            {
                await KickAsync(info.ConnectionId, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task KickUserEverywhereAsync(
            long subjectId,
            long userId,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            // 先踢本机：Redis 抖一下就封不了号是最难接受的失败模式
            await KickUserAsync(subjectId, userId, cancellationToken).ConfigureAwait(false);

            await PublishKickAsync(
                new KinnaKickCommand { SubjectId = subjectId, UserId = userId, Reason = reason },
                cancellationToken).ConfigureAwait(false);
        }

        public async Task KickClientEverywhereAsync(
            long appId,
            long subjectId,
            long userId,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            await KickClientAsync(appId, subjectId, userId, cancellationToken).ConfigureAwait(false);

            await PublishKickAsync(
                new KinnaKickCommand
                {
                    AppId = appId,
                    SubjectId = subjectId,
                    UserId = userId,
                    Reason = reason
                },
                cancellationToken).ConfigureAwait(false);
        }

        public async Task KickSubjectEverywhereAsync(
            long subjectId,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            await KickSubjectAsync(subjectId, cancellationToken).ConfigureAwait(false);

            await PublishKickAsync(
                new KinnaKickCommand { SubjectId = subjectId, UserId = 0, Reason = reason },
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 按客户端踢人，所有副本生效。
        ///
        /// 指令里 <c>SubjectId</c> 留 0：这是唯一一种不带租户的粒度，订阅端靠
        /// 「AppId 有值但租户为空」识别它。其它粒度缺租户还是当脏消息丢掉——
        /// 否则一条字段没填全的消息会被解释成「踢掉某个 app 的所有人」，代价大得多。
        /// </summary>
        public async Task KickAppEverywhereAsync(
            long appId,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            if (appId <= 0) return;

            await KickAppAsync(appId, cancellationToken).ConfigureAwait(false);

            await PublishKickAsync(
                new KinnaKickCommand { AppId = appId, SubjectId = 0, UserId = 0, Reason = reason },
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 广播踢人。失败只记日志和指标：本机已经踢完，其余副本的旧连接
        /// 最多再活一个租约周期（90s）就会被清扫摘掉，不值得把异常抛给调用方。
        /// </summary>
        private async Task PublishKickAsync(KinnaKickCommand command, CancellationToken cancellationToken)
        {
            if (_kickBus == null)
            {
                _logger.Debug($"[{_session.Hub}] 未注册 IKinnaKickBus<{typeof(THub).Name}>，踢人只作用于本副本");
                return;
            }

            try
            {
                // Origin 由实现按自己的实例 Id 填，避免这里和订阅端各算一份
                await _kickBus.PublishAsync(command, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                KinnaMetrics.RecordKickBroadcastFailed(_session.Hub);
                _logger.Warning(
                    $"[{_session.Hub}] 广播踢人失败，其余副本将靠租约过期回收: " +
                    $"subject={command.SubjectId} user={command.UserId} {ex.Message}");
            }
        }

        /// <summary>
        /// 取一个上行配额。没注册限流器时一律放行（对应通道的配额配 0 时它压根不建窗口）。
        ///
        /// 单独一个方法是因为 <c>_limiter?.TryAcquire(..., out var x)</c> 在 <c>_limiter</c> 为 null 时
        /// 不会给 <c>x</c> 赋值，后面就没法把它填进回执里。
        /// </summary>
        private bool AcquireUplink(string connectionId, KinnaUplinkChannel channel, out int retryAfterMs)
        {
            if (_limiter is null)
            {
                retryAfterMs = 0;
                return true;
            }

            return _limiter.TryAcquire(connectionId, channel, out retryAfterMs);
        }

        /// <summary>
        /// 登记用户 → 本实例的路由目录。失败只记 Warning，不阻断连接登记 ——
        /// Redis 抖动不能变成「连不上」，代价只是指向该用户的定向推送暂时找不到人（等下次心跳重写或客户端 Resync）。
        /// </summary>
        private async Task SyncRouteOwnerAsync(VivContextContent identity, CancellationToken cancellationToken)
        {
            if (_routeDirectory == null || _routeBus == null)
            {
                return;
            }

            var key = _session.Keys.UserKey(identity.SubjectId, identity.UserId);
            try
            {
                await _routeDirectory
                    .SetOwnerAsync(key, _routeBus.InstanceId, _routeTtl, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Warning(
                    $"[{_session.Hub}] 写入路由目录失败（不阻断连接，定向推送可能暂不可达）: " +
                    $"subject={identity.SubjectId} user={identity.UserId} {ex.Message}");
            }
        }

        /// <summary>
        /// 心跳续期：TTL 拉满，避免长连接还在、目录先过期。
        ///
        /// <para>必须走条件续期（<see cref="IKinnaRouteDirectory{THub}.RenewOwnerAsync"/>）而不是覆盖写：
        /// 用户在别处重连后目录已指向新实例，旧连接若在这里无条件 Set 会把 owner 抢回来，
        /// 之后旧连接注销还会因「值是自己」把新实例的目录删掉。续期被拒说明本机这条连接已过时，
        /// 不再续期即可（推送会按目录去新实例）。</para>
        /// </summary>
        private async Task RenewRouteOwnerAsync(long subjectId, long userId, CancellationToken cancellationToken)
        {
            if (_routeDirectory == null || _routeBus == null)
            {
                return;
            }

            var key = _session.Keys.UserKey(subjectId, userId);
            try
            {
                var renewed = await _routeDirectory
                    .RenewOwnerAsync(key, _routeBus.InstanceId, _routeTtl, cancellationToken)
                    .ConfigureAwait(false);

                if (!renewed)
                {
                    // 目录已被其它实例接管：本机这条连接是旧连接，不抢回所有权。
                    // 只记 Debug —— 旧连接还在 Ping 时会按心跳周期反复走到这里
                    _logger.Debug(
                        $"[{_session.Hub}] 路由目录已属于其它实例，本次不续期: subject={subjectId} user={userId}");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 每次 Ping 都可能走到这里，Redis 长时间不可用时只记 Debug 避免刷屏
                _logger.Debug($"[{_session.Hub}] 路由目录续期失败: subject={subjectId} user={userId} {ex.Message}");
            }
        }

        /// <summary>
        /// 释放路由目录：仅当本机已经没有该用户的连接（同用户的其它 App 可能还连着）才删，
        /// 且只删自己的那一条（宿主实现按值比对）。
        /// </summary>
        private async Task ReleaseRouteOwnerAsync(long subjectId, long userId, CancellationToken cancellationToken)
        {
            if (_routeDirectory == null || _routeBus == null)
            {
                return;
            }

            if (_session.Pool.GetConnectionIds(subjectId, userId).Count > 0)
            {
                return;
            }

            var key = _session.Keys.UserKey(subjectId, userId);
            try
            {
                await _routeDirectory
                    .RemoveOwnerAsync(key, _routeBus.InstanceId, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Debug($"[{_session.Hub}] 释放路由目录失败（靠 TTL 兜底）: subject={subjectId} user={userId} {ex.Message}");
            }
        }

        /// <summary>
        /// 在线态是可选的展示信息，不在投递路径上。实现抛异常时只降级，绝不往上抛：
        /// 在线态存储抖一下不该变成「新连接全建不起来」或「所有心跳拿不到 Pong」——
        /// 后者比 brownout 更彻底，客户端会同时掉线重连。
        ///
        /// 框架对查群、投递存储、清扫都已经是这个态度，唯独在线态以前把异常直接交给调用方，
        /// 等于把「能不能连上」的裁决权交给了一个展示型依赖。
        ///
        /// 但取消不算失败：调用方已经放弃这次请求/连接了，把取消吞掉会让后面的握手、
        /// 加组白跑一遍，还会在一条已经作废的连接上留下登记。
        /// </summary>
        private async Task PresenceSafelyAsync(Func<Task> call, string operation, CancellationToken cancellationToken = default)
        {
            try
            {
                await call().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                KinnaMetrics.RecordPresenceFailed(_session.Hub, operation);
                _logger.Warning($"[{_session.Hub}] 在线态 {operation} 失败，本次跳过（不影响连接）: {ex.Message}");
            }
        }
    }
}
