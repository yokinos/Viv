using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.Connections;
using Viv.Kinna.Ports;

namespace Viv.Kinna.Dispatch
{
    /// <summary>
    /// 收到 <see cref="KinnaRouteCommand"/> 后在**本实例**执行真正的下行投递。
    /// 只碰本地连接表：目标连接不在本机就是没命中（目录指向过期/实例迁移窗口），不抛错。
    ///
    /// <para>发送端剔除与 Mirror 都靠这份本地表完成：同一用户的所有 App 被入口亲和到同一实例，
    /// 所以发起端连接和目标用户连接（同一用户的其它端）一定都在同一台机器上，不用跨副本传
    /// connectionId。</para>
    /// </summary>
    public sealed class KinnaPushExecutor<THub> where THub : Hub
    {
        private readonly IKinnaSession<THub> _session;

        public KinnaPushExecutor(IKinnaSession<THub> session)
        {
            _session = session;
        }

        /// <summary>
        /// 执行一条定向指令。返回是否有实际收件目标（组播只要发出去就算 true）。
        /// </summary>
        public async Task<bool> ExecuteAsync(KinnaRouteCommand command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var payload = ParsePayload(command.PayloadJson);
            var excluded = ResolveExcludedSender(command);

            if (command.TargetKind == KinnaTargetKind.Group)
            {
                if (command.SubjectId <= 0 || command.GroupId <= 0)
                {
                    return false;
                }

                var groupName = _session.Keys.GroupName(command.SubjectId, command.GroupId);
                await _session.Sender
                    .SendToGroupAsync(groupName, command.Method, payload, excluded.Count == 0 ? null : excluded, cancellationToken)
                    .ConfigureAwait(false);
                return true;
            }

            if (command.SubjectId <= 0 || command.UserId <= 0)
            {
                return false;
            }

            var connectionIds = _session.Pool.GetConnectionIds(command.SubjectId, command.UserId);
            if (connectionIds.Count == 0)
            {
                return false;
            }

            if (excluded.Count > 0)
            {
                // 不原地改连接表的列表：GetConnectionIds 的实现可能返回池内的共享快照
                var set = excluded.ToHashSet(StringComparer.Ordinal);
                connectionIds = connectionIds.Where(id => !set.Contains(id)).ToList();
            }

            if (connectionIds.Count == 0)
            {
                return false;
            }

            await _session.Sender
                .SendToConnectionsAsync(connectionIds, command.Method, payload, cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// 发起端剔除：按发送方 AppId + 目标租户 + 用户 Id 查本机连接表。
        /// 与旧分发器的语义一致：任一字段缺失就不排除任何人。
        /// </summary>
        private List<string> ResolveExcludedSender(KinnaRouteCommand command)
        {
            if (!command.SkipSenderClient
                || command.SenderAppId <= 0
                || command.SenderSubjectId <= 0
                || command.SenderUserId <= 0)
            {
                return [];
            }

            return _session.Pool.GetConnectionIds(command.SenderAppId, command.SenderSubjectId, command.SenderUserId);
        }

        /// <summary>
        /// JSON → JsonElement。必须 Clone：JsonDocument 释放后 RootElement 会失效。
        /// </summary>
        private static JsonElement ParsePayload(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default;
            }

            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
    }
}
