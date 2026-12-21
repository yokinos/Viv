namespace Viv.Kinna.Options
{
    /// <summary>
    /// <c>VivOptions:KinnaOption</c> 节点本身：模块开关 + 各 Hub 配置清单。
    /// 公共项只有开关，每个 Hub 的配置完整写在 <see cref="Hubs"/> 的对应项里（不提供顶层共享默认）。
    /// </summary>
    public sealed class KinnaModuleOptions
    {
        /// <summary>
        /// 模块开关。<c>false</c> = 不再配置 SignalR 的进程级选项（每个 Hub 仍由宿主
        /// <c>AddKinna&lt;THub&gt;()</c> 自己装配）。
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 各 Hub 的配置，每项用 <see cref="KinnaOptions.HubName"/> 对应 <c>AddKinna&lt;THub&gt;()</c>。
        /// 没写的字段使用该项自身的代码默认值。
        /// </summary>
        public List<KinnaOptions> Hubs { get; set; } = [];
    }

    /// <summary>单个 Hub 的配置。时间粒度到秒的用 int（配合配置中心的写法），需要亚秒精度的用 TimeSpan。新增项给默认值，不配也能启动。</summary>
    public sealed class KinnaOptions
    {
        /// <summary>
        /// Hub 类型名（如 <c>"ChatHub"</c>），用来把 <c>VivOptions:KinnaOption:Hubs</c> 数组里的这一项
        /// 对应到 <c>AddKinna&lt;THub&gt;()</c>。每项必填。
        /// </summary>
        public string? HubName { get; set; }

        /// <summary>
        /// Hub 的映射路径。
        /// </summary>
        public string HubPath { get; set; } = "/kinna";

        /// <summary>
        /// 是否把异常细节发给客户端，生产环境要关。
        /// </summary>
        public bool EnableDetailedErrors { get; set; }

        /// <summary>
        /// 用户 Key 和群名的前缀。组名只在进程内有效，改前缀不影响已经连上的客户端；
        /// 但一个进程里装两个 Hub 时必须不同，否则会串组。
        /// </summary>
        public string Prefix { get; set; } = "kinna";

        /// <summary>
        /// 连接租约时长，超过这么久没收到 Ping 的连接会被清掉。
        /// </summary>
        public int EntryTtlSeconds { get; set; } = 90;

        /// <summary>
        /// 租约清扫间隔。
        /// </summary>
        public int SweepIntervalSeconds { get; set; } = 60;

        /// <summary>
        /// 投递确认最多逐个记多少条消息 Id。超出后只留水位，等于「全部标记已收到」；
        /// 配 0 表示从不记 Id，只留水位。存储实现按这个数决定要不要清理。
        /// </summary>
        public int DeliveryIdLimit { get; set; } = 200;

        /// <summary>
        /// 每连接的上行配额：窗口内允许几次 Ack / Resync。配 0 表示不限流。
        /// 限流只挡高频请求，不惩罚客户端——被挡下的 Ack 下次照常上报。
        ///
        /// 只管「命令」（要碰存储的那两个）。心跳有自己的一档，见
        /// <see cref="UplinkHeartbeatPermitLimit"/>：两者成本差一个数量级，共用一个桶会互相拖累。
        /// </summary>
        public int UplinkPermitLimit { get; set; } = 20;

        /// <summary>
        /// 上行配额的窗口长度，配合 <see cref="UplinkPermitLimit"/> 使用。
        /// </summary>
        public int UplinkWindowSeconds { get; set; } = 10;

        /// <summary>
        /// 每连接的心跳配额：窗口内允许几次 Ping。默认 60 次 / 10 秒，配 0 表示心跳不限流。
        ///
        /// 为什么单独一档：Ping 每次是 2-3 次 Redis 往返（<c>EXIST</c> + <c>EXPIRE</c>，
        /// 键过期时多一次 <c>INCREMENT</c>），谈不上便宜，所以需要挡；但它同时是
        /// 「不续租就会被清扫」的保命操作，被挡一次就可能掉线。
        ///
        /// 和 <see cref="UplinkPermitLimit"/> 共用一个桶时，大群刷屏把配额吃光的那一下
        /// 会正好把心跳一起挡掉——客户端越急越掉线，掉线重连又更急。
        ///
        /// 正常客户端 30-60 秒 Ping 一次（10 秒窗口内最多 1 次），这里留了几十倍余量，
        /// 挡的只是「每几十毫秒 Ping 一次」的失控客户端。
        /// </summary>
        public int UplinkHeartbeatPermitLimit { get; set; } = 60;

        /// <summary>
        /// 心跳配额的窗口长度，配合 <see cref="UplinkHeartbeatPermitLimit"/> 使用。
        /// </summary>
        public int UplinkHeartbeatWindowSeconds { get; set; } = 10;

        /// <summary>
        /// 是否注册连接数健康检查。
        /// </summary>
        public bool EnableHealthCheck { get; set; } = true;

        /// <summary>
        /// 是否启用 SignalR 传输，默认开。关掉之后 <c>MapKinnaHub</c> 变成空操作，
        /// 下行只走原生 WebSocket，连接表里查不到的目标直接丢弃（没有 SignalR 兜底）。
        ///
        /// 只服务引不进 SignalR 客户端的场景（小程序、嵌入式设备）时关掉，可以省掉
        /// 每次群发往 SignalR 那侧的空调用，也不会因为漏删 <c>MapKinnaHub</c> 就把
        /// <c>/hubs/*</c> 暴露出去。
        ///
        /// 注意 <c>AddSignalR()</c> 仍然会被调用：它的注册发生在配置绑定之前，
        /// 无法按这个开关跳过。但关掉时不再解析 <c>IHubContext&lt;THub&gt;</c>，
        /// 也没有任何端点映射，不会产生对外暴露面。
        /// </summary>
        public bool EnableSignalR { get; set; } = true;

        /// <summary>
        /// 同一个客户端（租户 + 用户 + AppId）只保留一条连接。新连接进来时踢掉旧的，
        /// 避免重装、重连在连接表里留下幽灵连接。
        ///
        /// 本副本上的旧连接直接踢；别的副本上的靠广播（<see cref="Ports.IKinnaKickBus{THub}"/>）
        /// 让对方踢掉「比自己更旧」的那条——没注册广播通道时只有本副本生效。配 false 关闭。
        /// </summary>
        public bool SingleConnectionPerApp { get; set; } = true;

        /// <summary>
        /// 原生 WebSocket 的挂载路径。空串表示不启用，只跑 SignalR。
        ///
        /// 这里配的是**下游**路径，不要带网关的 <c>/ws</c> 前缀：网关把
        /// <c>/ws/{短名}/**</c> 改写成 <c>/**</c>，客户端连 <c>/ws/hertalink/chat-ws</c>，
        /// 到达本进程的就是 <c>/chat-ws</c>。网关只在 <c>/ws</c> 前缀下从 query string 取
        /// access_token（SignalR 的 <c>/hubs/*</c> 走自己的约定）。
        /// </summary>
        public string WebSocketPath { get; set; } = string.Empty;

        /// <summary>
        /// 单条原生连接待发队列的帧数上限。填满说明客户端跟不上，直接断开让客户端重连补拉，
        /// 继续排队只会把服务端内存吃掉。
        /// </summary>
        public int WebSocketQueueCapacity { get; set; } = 512;

        /// <summary>
        /// 单条原生连接的有序指令（Ack / Resync）待处理队列深度。满了就丢弃新来的那条并回一帧
        /// Throttled，读循环绝不停下等它——停下会让排在后面的心跳一起堵死，客户端判定掉线重连。
        ///
        /// 和 <see cref="WebSocketQueueCapacity"/> 是两条方向相反的队列：那个管「发不出去」，
        /// 这个管「处理不过来」。调大它只是把内存换成更多的排队时间，慢存储下该丢还是要丢，
        /// 唯一稳妥的做法是让下游别慢。配 0 或负数用默认值 64。
        /// </summary>
        public int WebSocketSerialQueueCapacity { get; set; } = 64;

        /// <summary>
        /// 上行单帧的字节上限。超了直接拒帧。上行只有 Ping/Ack/Resync 三种指令，
        /// 正常不会超过几百字节，给到 32KB 是留余量。
        /// </summary>
        public int WebSocketMaxMessageBytes { get; set; } = 32 * 1024;

        /// <summary>
        /// Kestrel 主动发 WebSocket ping 帧的间隔。0 表示用宿主默认值。
        /// 这个 ping 是协议层控制帧，与业务的心跳不同：它负责发现 TCP 半开，
        /// 业务心跳负责续租。
        ///
        /// `UseWebSockets` 是进程级的，多 Hub 时只能有一个值：第二个 Hub 配了不同的值会在启动时直接报错，
        /// 不静默取第一个。
        /// </summary>
        public int WebSocketKeepAliveSeconds { get; set; } = 30;

        /// <summary>
        /// 等关闭帧真正写出去的上限。超了说明写循环已死或客户端根本不读，调用方直接硬断。
        /// 只有在「关闭是这次收尾的主因」时才等它，软踢/停机走各自的宽限。
        /// </summary>
        public TimeSpan WebSocketCloseTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// 软踢之后等写循环排空的宽限，到点硬断。必须短于 <see cref="WebSocketCloseTimeout"/>。
        /// </summary>
        public TimeSpan WebSocketTerminateGrace { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// 停机时给每条连接补发 1012 关闭帧的等待上限。停机是同步回调，给得比软踢更短：
        /// 目标是「让客户端知道原因」，不是「保证送达」。
        ///
        /// 200ms 在冷启动/线程池有压力时连一帧都写不完，实测会偶发拿不到 1012，
        /// 所以给到 500ms；仍远短于 <see cref="WebSocketCloseTimeout"/>。
        /// </summary>
        public TimeSpan WebSocketShutdownGrace { get; set; } = TimeSpan.FromMilliseconds(500);

        /// <summary>
        /// 浅拷贝一份。每个 Hub 在匹配到的配置项上做自己的覆盖（代码回调），必须拷一份，
        /// 否则两个 Hub 会共用同一个对象、互相改对方的 HubPath / Prefix。
        /// 属性全是值类型和 string，浅拷贝等同于深拷贝；以后加引用类型字段要改成显式复制。
        /// </summary>
        public KinnaOptions Clone() => (KinnaOptions)MemberwiseClone();
    }
}
