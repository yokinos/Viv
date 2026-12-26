using System.Diagnostics.Metrics;

namespace Viv.Kinna.WebSockets
{
    /// <summary>
    /// 原生 WebSocket 传输专属指标。和核心 <c>KinnaMetrics</c> 共用同一个 Meter 名（<c>Viv.Kinna</c>），
    /// AddMeter 名单不必改；指标名和标签值只由本传输发声，所以定义留在这个模块里。
    /// </summary>
    public static class KinnaWebSocketMetrics
    {
        public const string MeterName = "Viv.Kinna";

        private static readonly Meter Meter = new(MeterName, "1.0.0");

        /// <summary>原生 WebSocket 在 Upgrade 之前被拒的次数，标签 reason 见 <see cref="KinnaWebSocketRejectReasons"/></summary>
        private static readonly Counter<long> WebSocketRejectedCounter = Meter.CreateCounter<long>("kinna.ws.rejected");

        /// <summary>原生连接关闭次数，标签 reason 见 <see cref="KinnaWebSocketCloseReasons"/></summary>
        private static readonly Counter<long> WebSocketClosedCounter = Meter.CreateCounter<long>("kinna.ws.closed");

        /// <summary>
        /// 没有写出去就被丢弃的下行帧：目标连接不在本机且没有兜底通道，
        /// 或者在本机但待发队列满了。标签 reason 见 <see cref="KinnaSendDropReasons"/>
        /// </summary>
        private static readonly Counter<long> OrphanedSendCounter = Meter.CreateCounter<long>("kinna.send.orphaned");

        /// <summary>
        /// 本条连接的有序指令队列满、上行帧被丢弃的次数，标签 method 是 ack/resync/other。
        /// 和 <c>kinna.uplink.throttled</c> 不是一回事：那个是业务配额（每秒 N 次），
        /// 这个是服务端自己排不下——出现就说明存储慢了或者客户端在刷。
        /// </summary>
        private static readonly Counter<long> InboundDroppedCounter = Meter.CreateCounter<long>("kinna.ws.inbound.dropped");

        /// <summary>
        /// 记一次「没有通道可用而丢弃」的下行帧。<paramref name="count"/> 是一次丢弃的条数：
        /// 群发时按条累加，别在调用侧循环 Add。
        /// </summary>
        public static void RecordOrphanedSend(string hub, string reason, int count = 1)
        {
            if (count <= 0)
            {
                return;
            }

            OrphanedSendCounter.Add(count, HubTag(hub), new KeyValuePair<string, object?>("reason", reason));
        }

        /// <summary>记一次「有序队列满、上行帧被丢弃」。<paramref name="method"/> 必须来自白名单（ack / resync / other）</summary>
        public static void RecordInboundDropped(string hub, string method) =>
            InboundDroppedCounter.Add(1, HubTag(hub), new KeyValuePair<string, object?>("method", method));

        public static void RecordWebSocketRejected(string hub, string reason) =>
            WebSocketRejectedCounter.Add(1, HubTag(hub), new KeyValuePair<string, object?>("reason", reason));

        public static void RecordWebSocketClosed(string hub, string reason) =>
            WebSocketClosedCounter.Add(1, HubTag(hub), new KeyValuePair<string, object?>("reason", reason));

        private static KeyValuePair<string, object?> HubTag(string hub) => new("hub", hub);
    }

    /// <summary>下行帧没有写出去就丢了的原因。值进指标标签，别随手改。</summary>
    public static class KinnaSendDropReasons
    {
        /// <summary>目标连接不在本机，且 SignalR 传输被关掉，无处可发</summary>
        public const string SignalRDisabled = "signalr_disabled";

        /// <summary>
        /// 目标连接在本机、仍算活着，但待发队列满，这一帧挤不进去。
        /// 软踢帧走这条：客户端只会看到断线，看不到 <c>ForceDisconnect</c> 带的原因
        /// </summary>
        public const string WebSocketQueueFull = "websocket_queue_full";
    }

    /// <summary>
    /// 有序队列满时丢弃的上行帧，指标标签的取值。只认这三档：Ack / Resync 用协议里的
    /// 指令名，其余一律折算成 other，免得客户端随便塞个 type 就多出一条时间序列。
    /// </summary>
    public static class KinnaInboundDroppedMethods
    {
        /// <summary>既不是 ack 也不是 resync 的指令（含客户端瞎编的 type）</summary>
        public const string Other = "other";
    }

    /// <summary>原生连接在建立前被拒的原因。值进指标标签，别随手改，改了历史面板就对不上。</summary>
    public static class KinnaWebSocketRejectReasons
    {
        /// <summary>请求不是 WebSocket 升级</summary>
        public const string NotUpgrade = "not_upgrade";

        /// <summary>没注册身份解析器，等于没有鉴权，一律拒绝</summary>
        public const string NoResolver = "no_resolver";

        /// <summary>准入判定不通过</summary>
        public const string Admission = "admission";

        /// <summary>身份不完整（准入放行但解析结果为空）</summary>
        public const string NoIdentity = "no_identity";

        /// <summary>登记失败（身份缺字段）</summary>
        public const string RegisterFailed = "register_failed";

        /// <summary>声明了子协议但一个都不认识（多半是客户端版本比服务端新）</summary>
        public const string SubProtocol = "subprotocol";
    }

    /// <summary>原生连接关闭的原因。值进指标标签，别随手改。</summary>
    public static class KinnaWebSocketCloseReasons
    {
        /// <summary>客户端发来关闭帧</summary>
        public const string ClientClosed = "client";

        /// <summary>待发队列满，慢客户端被踢</summary>
        public const string QueueFull = "queue_full";

        /// <summary>上行帧超过上限</summary>
        public const string FrameTooLarge = "frame_too_large";

        /// <summary>写循环发送失败（对端已断、socket 出错）</summary>
        public const string SendFailed = "send_failed";

        /// <summary>服务端已不认这条连接（租约被清扫、被别的副本踢掉）</summary>
        public const string Expired = "expired";

        /// <summary>服务端主动软踢后关闭</summary>
        public const string Terminated = "terminated";

        /// <summary>关闭帧在超时内没写出去（写循环已死或客户端根本不读）</summary>
        public const string CloseTimeout = "close_timeout";

        /// <summary>进程停机</summary>
        public const string Shutdown = "shutdown";

        /// <summary>停机时连 1012 都塞不进队列（慢客户端），只能硬断</summary>
        public const string ShutdownUnsent = "shutdown_unsent";
    }
}
