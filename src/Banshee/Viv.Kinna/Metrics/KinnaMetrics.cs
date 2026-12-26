using System.Diagnostics.Metrics;

namespace Viv.Kinna.Metrics
{
    /// <summary>
    /// 长连接核心的传输无关指标。Meter 名要加进 Viv.Aspire.ServiceDefaults 的 AddMeter 名单才会进 OTLP。
    /// 指标都带 hub 标签，一个进程装多个 Hub 时能分开看。
    ///
    /// 传输专属指标在各自传输模块里（原生 WebSocket 的在 <c>Viv.Kinna.WebSockets.KinnaWebSocketMetrics</c>），
    /// 共用同一个 Meter 名 <see cref="MeterName"/>。
    /// </summary>
    public static class KinnaMetrics
    {
        public const string MeterName = "Viv.Kinna";

        private static readonly Meter Meter = new(MeterName, "1.0.0");

        /// <summary>本副本活跃连接数，标签 transport 区分 signalr 与 websocket</summary>
        private static readonly UpDownCounter<long> ConnectionCounter = Meter.CreateUpDownCounter<long>("kinna.connections");

        /// <summary>推送次数，标签 kind 由业务自定，result 是 ok/skipped/failed</summary>
        private static readonly Counter<long> DispatchCounter = Meter.CreateCounter<long>("kinna.dispatch");

        /// <summary>事件署名与调用者不一致的次数。模拟发送、机器人代发会出现在这里，不是错误</summary>
        private static readonly Counter<long> IdentityOverrideCounter = Meter.CreateCounter<long>("kinna.identity.override");

        /// <summary>被上行配额挡下的请求，标签 method 是 Ping/Ack/Resync</summary>
        private static readonly Counter<long> UplinkThrottledCounter = Meter.CreateCounter<long>("kinna.uplink.throttled");

        /// <summary>群成员查询或加组失败的次数。连接照常建立，只是这次没进组</summary>
        private static readonly Counter<long> GroupSubscriptionFailedCounter = Meter.CreateCounter<long>("kinna.groups.failed");

        /// <summary>投递确认落库失败的次数。客户端收到 Failed 会重报</summary>
        private static readonly Counter<long> AckFailedCounter = Meter.CreateCounter<long>("kinna.ack.failed");

        /// <summary>重连对齐读取水位失败的次数。降级成「要求补拉」，连接不拆</summary>
        private static readonly Counter<long> ResyncFailedCounter = Meter.CreateCounter<long>("kinna.resync.failed");

        /// <summary>本副本执行的跨副本踢人次数。长期为 0 说明广播通道没接上或订阅掉了</summary>
        private static readonly Counter<long> RemoteKickCounter = Meter.CreateCounter<long>("kinna.kick.remote");

        /// <summary>广播踢人失败的次数。本机已经踢过，其余副本改由租约过期兜底</summary>
        private static readonly Counter<long> KickBroadcastFailedCounter = Meter.CreateCounter<long>("kinna.kick.broadcast.failed");

        /// <summary>
        /// 软踢帧下发失败的次数。连接已经从连接表摘掉，收尾交给端点关闭或租约过期；
        /// 出现说明传输层在抖（或对端已断），踢人链路本身不会因此中断
        /// </summary>
        private static readonly Counter<long> KickFailedCounter = Meter.CreateCounter<long>("kinna.kick.failed");

        /// <summary>
        /// 收到但因待处理队列满而丢弃的跨副本踢人指令。非零说明副本在处理上卡住了
        /// （或者在批量封号），被丢的那些用户要等租约过期才断
        /// </summary>
        private static readonly Counter<long> RemoteKickDroppedCounter = Meter.CreateCounter<long>("kinna.kick.remote.dropped");

        /// <summary>
        /// 在线态（上线/续租/下线）写入失败的次数，标签 op 是 online/offline/renew。
        /// 在线态只是展示信息，失败只降级、不影响连接——出现说明背后的存储抖了
        /// </summary>
        private static readonly Counter<long> PresenceFailedCounter = Meter.CreateCounter<long>("kinna.presence.failed");

        public static void ConnectionAdded(string hub, string transport) =>
            ConnectionCounter.Add(1, HubTag(hub), TransportTag(transport));

        public static void ConnectionRemoved(string hub, string transport) =>
            ConnectionCounter.Add(-1, HubTag(hub), TransportTag(transport));

        public static void RecordDispatch(string hub, string kind, string result) =>
            DispatchCounter.Add(1,
                HubTag(hub),
                new KeyValuePair<string, object?>("kind", kind),
                new KeyValuePair<string, object?>("result", result));

        public static void RecordIdentityOverride(string hub) => IdentityOverrideCounter.Add(1, HubTag(hub));

        public static void RecordUplinkThrottled(string hub, string method) =>
            UplinkThrottledCounter.Add(1, HubTag(hub), new KeyValuePair<string, object?>("method", method));

        /// <summary>记一次在线态写入失败。<paramref name="operation"/> 是 online/offline/renew</summary>
        public static void RecordPresenceFailed(string hub, string operation) =>
            PresenceFailedCounter.Add(1, HubTag(hub), new KeyValuePair<string, object?>("op", operation));

        public static void RecordGroupSubscriptionFailed(string hub) => GroupSubscriptionFailedCounter.Add(1, HubTag(hub));

        public static void RecordAckFailed(string hub) => AckFailedCounter.Add(1, HubTag(hub));

        public static void RecordResyncFailed(string hub) => ResyncFailedCounter.Add(1, HubTag(hub));

        public static void RecordRemoteKick(string hub) => RemoteKickCounter.Add(1, HubTag(hub));

        public static void RecordKickBroadcastFailed(string hub) => KickBroadcastFailedCounter.Add(1, HubTag(hub));

        /// <summary>记一次软踢帧下发失败。连接已摘表，不影响后续连接与广播</summary>
        public static void RecordKickFailed(string hub) => KickFailedCounter.Add(1, HubTag(hub));

        public static void RecordRemoteKickDropped(string hub) => RemoteKickDroppedCounter.Add(1, HubTag(hub));

        private static KeyValuePair<string, object?> HubTag(string hub) => new("hub", hub);

        private static KeyValuePair<string, object?> TransportTag(string transport) => new("transport", transport);
    }
}
