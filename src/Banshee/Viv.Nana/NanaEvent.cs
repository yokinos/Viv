namespace Viv.Nana
{
    /// <summary>
    /// 跨进程事件基类（走 <see cref="Options.NanaOptions.Provider"/> 选定的 MQ 传输：RabbitMQ / Pulsar，
    /// 消费端是 VivConsumer&lt;T&gt;）。发布路由/订阅拓扑由传输适配器决定，事件契约本身与 MQ 无关。
    /// </summary>
    [Serializable]
    public abstract class NanaEvent
    {
        /// <summary>
        /// 投递来源：直接发出 / 发件箱投递器 / 定时任务作业
        /// </summary>
        public DeliverySource DeliverySource { get; set; } = DeliverySource.Direct;
    }
}