using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.Connections;
using Viv.Kinna.Metrics;
using Viv.Kinna.Ports;
using Viv.Log;

namespace Viv.Kinna.Dispatch
{
    /// <summary>
    /// 通用投递流程。业务只写 IKinnaPusher，这里负责校验计划、查连接、发送和记账。
    /// </summary>
    public sealed class KinnaMessageDispatcher<THub, TEvent> : IKinnaMessageDispatcher<THub, TEvent>
        where THub : Hub
    {
        private readonly IKinnaSession<THub> _session;
        private readonly IKinnaPusher<TEvent> _pusher;
        private readonly ILoggerContract _logger;
        private readonly IKinnaRouteDirectory<THub>? _routeDirectory;
        private readonly IKinnaRouteBus<THub>? _routeBus;
        private readonly KinnaPushExecutor<THub>? _executor;

        /// <summary>
        /// 注入带 Hub 标记的契约而不是裸的 <see cref="IKinnaPusher{TEvent}"/>：
        /// 裸接口只有事件维度，两个 Hub 用同一事件类型时后注册的会盖掉先注册的，
        /// 这里会拿到别的 Hub 的 Pusher。
        ///
        /// <para><paramref name="routeDirectory"/> + <paramref name="routeBus"/> + <paramref name="executor"/>
        /// 三个都注入时才启用定向路由（查目录 → 本地执行或发到所属实例）；缺任一个退回旧的「本副本过滤」路径。
        /// 这样没接 Redis 的宿主/测试不需要为它准备任何东西，单测构造签名也不用改。</para>
        /// </summary>
        public KinnaMessageDispatcher(
            IKinnaSession<THub> session,
            IKinnaPusher<THub, TEvent> pusher,
            ILoggerContract logger,
            IKinnaRouteDirectory<THub>? routeDirectory = null,
            IKinnaRouteBus<THub>? routeBus = null,
            KinnaPushExecutor<THub>? executor = null)
        {
            _session = session;
            _pusher = pusher;
            _logger = logger;
            _routeDirectory = routeDirectory;
            _routeBus = routeBus;
            _executor = executor;
        }

        private bool UseRouting => _routeDirectory != null && _routeBus != null && _executor != null;

        public async Task<KinnaPushOutcome> DispatchAsync(
            TEvent evt,
            KinnaPushContext? context,
            CancellationToken cancellationToken = default)
        {
            KinnaPushPlan? plan;
            try
            {
                plan = _pusher.Plan(evt, context);
            }
            catch (Exception ex)
            {
                _logger.Error($"[{_session.Hub}] 生成推送计划失败", ex);
                KinnaMetrics.RecordDispatch(_session.Hub, "unknown", "failed");
                return KinnaPushOutcome.Failed;
            }

            if (plan is null)
            {
                KinnaMetrics.RecordDispatch(_session.Hub, "unknown", "dropped");
                return KinnaPushOutcome.Dropped;
            }

            // 代发是正常场景，和调用者对不上只留一条审计
            if (plan.AuthorId != 0 && context != null && plan.AuthorId != context.UserId)
            {
                _logger.Info(
                    $"以他人名义发送: hub={_session.Hub} 调用者={context.UserId} 署名={plan.AuthorId} " +
                    $"租户={plan.Target.SubjectId} 传输Id={context.TransportMessageId}");
                KinnaMetrics.RecordIdentityOverride(_session.Hub);
            }

            if (UseRouting)
            {
                try
                {
                    var outcome = await RouteAsync(plan, context, cancellationToken).ConfigureAwait(false);
                    KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, outcome switch
                    {
                        KinnaPushOutcome.Success => "ok",
                        KinnaPushOutcome.Skipped => "skipped",
                        KinnaPushOutcome.Dropped => "dropped",
                        _ => "failed"
                    });
                    return outcome;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error($"[{_session.Hub}] 定向推送失败: kind={plan.Kind} method={plan.Method}", ex);
                    KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "failed");
                    return KinnaPushOutcome.Failed;
                }
            }

            try
            {
                // 发起这次请求的那个客户端。它已经通过接口返回拿到了结果，不再吃推送，
                // 这样每条消息对每条连接至多一次，客户端不用去重
                var excluded = ResolveSenderClientConnections(plan, context, plan.Target.SubjectId);

                if (plan.Target.Kind == KinnaTargetKind.Group)
                {
                    if (plan.Target.SubjectId <= 0 || plan.Target.GroupId <= 0)
                    {
                        _logger.Warning(
                            $"[{_session.Hub}] 群推送缺少租户或群 Id，已丢弃: kind={plan.Kind} " +
                            $"subject={plan.Target.SubjectId} group={plan.Target.GroupId}");
                        KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "dropped");
                        return KinnaPushOutcome.Dropped;
                    }

                    // 组名只在这里生成：业务只给租户和群 Id，拼错了不会静默发错人
                    var groupName = _session.Keys.GroupName(plan.Target.SubjectId, plan.Target.GroupId);

                    // 发送方的其它端不用另外补投：它们本来就是群成员，这次组播就覆盖了。
                    // 只需要把发起端剔掉，否则发送的这台设备会收到自己刚发的消息
                    await _session.Sender
                        .SendToGroupAsync(groupName, plan.Method, plan.Payload, excluded.Count == 0 ? null : excluded, cancellationToken)
                        .ConfigureAwait(false);

                    KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "ok");
                    return KinnaPushOutcome.Success;
                }

                if (plan.Target.SubjectId <= 0 || plan.Target.UserId <= 0)
                {
                    _logger.Warning($"[{_session.Hub}] 单聊推送缺少租户或用户，已丢弃: kind={plan.Kind}");
                    KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "dropped");
                    return KinnaPushOutcome.Dropped;
                }

                var targets = CollectTargets(plan, context, excluded);
                if (targets.Count == 0)
                {
                    // 每个副本都收到全量消息，查不到就是人没连在这台机器上
                    KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "skipped");
                    return KinnaPushOutcome.Skipped;
                }

                await _session.Sender
                    .SendToConnectionsAsync(targets, plan.Method, plan.Payload, cancellationToken)
                    .ConfigureAwait(false);

                KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "ok");
                return KinnaPushOutcome.Success;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 主机停机 / 请求取消不是「推送失败」。记成 failed 会让消费者去重投，
                // 而实际是没人再收这条消息了——停机期间刷一片 failed 指标还会淹掉真故障。
                // 原样抛出去，交给消费者自己的取消处理
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error($"[{_session.Hub}] 推送失败: kind={plan.Kind} method={plan.Method}", ex);
                KinnaMetrics.RecordDispatch(_session.Hub, plan.Kind, "failed");
                return KinnaPushOutcome.Failed;
            }
        }

        /// <summary>
        /// 定向路由：组目标广播给所有实例；用户目标按路由目录查到所属实例，
        /// 在本机直接执行、其它实例经控制通道单播过去。
        ///
        /// <para>单聊的「接收方 + 发送方其它端」拆成多个用户目标分别路由（同一用户的所有 App 已被
        /// 入口亲和到同一实例）：接收方按接收方目录，署名作者按作者目录；同一用户时只算一个目标，
        /// 由执行端按连接 Id 去重。发起端剔除由执行端用**本机**连接表算 —— 同一用户同机，查得到。</para>
        ///
        /// <para>目录查不到 = 该用户当前没有在线副本（离线，或登记还没写成功），按 Skipped 处理；
        /// 不退回广播，避免离线用户消息把成本摊回所有副本。目录指向本机但本机连接表查不到
        /// （目录残留、连接刚被摘）同样按 Skipped 记。</para>
        /// </summary>
        private async Task<KinnaPushOutcome> RouteAsync(
            KinnaPushPlan plan,
            KinnaPushContext? context,
            CancellationToken cancellationToken)
        {
            if (plan.Target.Kind == KinnaTargetKind.Group)
            {
                if (plan.Target.SubjectId <= 0 || plan.Target.GroupId <= 0)
                {
                    _logger.Warning(
                        $"[{_session.Hub}] 群推送缺少租户或群 Id，已丢弃: kind={plan.Kind} " +
                        $"subject={plan.Target.SubjectId} group={plan.Target.GroupId}");
                    return KinnaPushOutcome.Dropped;
                }

                // 组目标不查目录：群成员散在各个副本上，广播一次、各实例只发本地组员
                var groupCommand = BuildRouteCommand(plan, plan.Target.SubjectId, userId: 0, SerializePayload(plan.Payload), context);
                await _routeBus!.PublishToAllAsync(groupCommand, cancellationToken).ConfigureAwait(false);
                return KinnaPushOutcome.Success;
            }

            if (plan.Target.SubjectId <= 0 || plan.Target.UserId <= 0)
            {
                _logger.Warning($"[{_session.Hub}] 单聊推送缺少租户或用户，已丢弃: kind={plan.Kind}");
                return KinnaPushOutcome.Dropped;
            }

            var payloadJson = SerializePayload(plan.Payload);

            // 需要投递的用户：接收方；开了 MirrorToSender 再加署名作者（代发时作者未必是调用者）
            var targetUserIds = new List<long>(2) { plan.Target.UserId };
            if (plan.MirrorToSender)
            {
                var authorId = plan.AuthorId > 0 ? plan.AuthorId : context?.UserId ?? 0;
                if (authorId > 0 && authorId != plan.Target.UserId)
                {
                    targetUserIds.Add(authorId);
                }
            }

            var sent = false;
            foreach (var targetUserId in targetUserIds)
            {
                var userKey = _session.Keys.UserKey(plan.Target.SubjectId, targetUserId);
                var owner = await _routeDirectory!.GetOwnerAsync(userKey, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(owner))
                {
                    continue;
                }

                var command = BuildRouteCommand(plan, plan.Target.SubjectId, targetUserId, payloadJson, context);
                if (string.Equals(owner, _routeBus!.InstanceId, StringComparison.Ordinal))
                {
                    // 目标就在本机：直接走本地连接表，不经 Redis 绕一圈。
                    // 用执行结果记账：目录可能指向本机但连接刚被踢/注销（TTL 内的残留），
                    // 这种没找到任何连接的情况必须按 Skipped 记，不能报成 Success
                    var delivered = await _executor!.ExecuteAsync(command, cancellationToken).ConfigureAwait(false);
                    if (delivered)
                    {
                        sent = true;
                    }
                }
                else
                {
                    await _routeBus.PublishToInstanceAsync(owner, command, cancellationToken).ConfigureAwait(false);
                    sent = true;
                }
            }

            return sent ? KinnaPushOutcome.Success : KinnaPushOutcome.Skipped;
        }

        private KinnaRouteCommand BuildRouteCommand(
            KinnaPushPlan plan,
            long subjectId,
            long userId,
            string payloadJson,
            KinnaPushContext? context)
        {
            // 发起端剔除沿用旧语义：按目标租户 + 发送方 AppId/UserId 查连接表。
            // 发送方的其它 App 已因入口亲和落在同一实例，执行端查本地表就能全部排掉。
            return new KinnaRouteCommand
            {
                TargetKind = plan.Target.Kind,
                SubjectId = subjectId,
                UserId = userId,
                GroupId = plan.Target.Kind == KinnaTargetKind.Group ? plan.Target.GroupId : 0,
                Method = plan.Method,
                PayloadJson = payloadJson,
                PlanKind = plan.Kind,
                SkipSenderClient = plan.SkipSenderClient,
                SenderAppId = context?.AppId ?? 0,
                SenderSubjectId = subjectId,
                SenderUserId = context?.UserId ?? 0
            };
        }

        /// <summary>
        /// 载荷序列化一次随指令走。用 Web 选项（camelCase），与 Kinna 原生 WebSocket 的
        /// <c>JsonSerializerOptions(JsonSerializerDefaults.Web)</c> 一致；执行端以 JsonElement 原样下发给两种传输。
        /// </summary>
        private static string SerializePayload(object? payload)
            => payload is null ? "null" : JsonSerializer.Serialize(payload, payload.GetType(), PayloadJsonOptions);

        private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web);

        /// <summary>
        /// 单聊的实际投递目标：接收方 + 发送方的其它端，剔掉发起端，同一条连接只留一份。
        ///
        /// 自己给自己发时「接收方」和「发送方」是同一批连接，两路查出来会重叠，
        /// 所以必须按连接 Id 去重——否则那台设备会收到两条一模一样的消息。
        /// 这一层去重是服务端的事：客户端只管按收到的帧渲染，不需要自己认哪条是重复的。
        /// </summary>
        private List<string> CollectTargets(KinnaPushPlan plan, KinnaPushContext? context, List<string> excluded)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var targets = new List<string>();

            void Add(List<string> connectionIds)
            {
                foreach (var connectionId in connectionIds)
                {
                    if (seen.Add(connectionId))
                    {
                        targets.Add(connectionId);
                    }
                }
            }

            Add(_session.Pool.GetConnectionIds(plan.Target.SubjectId, plan.Target.UserId));

            // 群聊不走这里：发送方的端本来就在组里，组播已经覆盖
            if (plan.MirrorToSender)
            {
                // 代发时署名人和调用者不是同一个：要同步的是署名人的那台设备
                var authorId = plan.AuthorId > 0 ? plan.AuthorId : context?.UserId ?? 0;
                if (authorId > 0 && authorId != plan.Target.UserId)
                {
                    Add(_session.Pool.GetConnectionIds(plan.Target.SubjectId, authorId));
                }
            }

            if (excluded.Count > 0)
            {
                targets.RemoveAll(excluded.Contains);
            }

            return targets;
        }

        /// <summary>
        /// 找出「发起这次请求的那个客户端」在本机上的连接。
        ///
        /// 用 AppId + 用户 + 租户定位，不靠连接 Id：HTTP 请求和长连接可能落在不同副本上，
        /// 但每台副本只推本机连接，所以持有这条连接的副本查出来非空、由它把发起端剔掉；
        /// 不持有它的副本查出来是空的，本来也推不到那个端。
        ///
        /// 计划里关掉 <c>SkipSenderClient</c>、没有信封、或信封没带 AppId 时返回空，等于不排除任何人。
        /// </summary>
        private List<string> ResolveSenderClientConnections(KinnaPushPlan plan, KinnaPushContext? context, long subjectId)
        {
            if (!plan.SkipSenderClient || context is null)
            {
                return [];
            }

            if (context.AppId <= 0 || context.UserId <= 0 || subjectId <= 0)
            {
                return [];
            }

            return _session.Pool.GetConnectionIds(context.AppId, subjectId, context.UserId);
        }
    }
}
