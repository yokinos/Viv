namespace Viv.Nana.Abstractions
{
    /// <summary>
    /// 消费者订阅拓扑：队列/订阅由同服务多副本共享，还是每实例独占。
    /// 切换会改变队列/订阅名、持久化方式与 PerInstance 的并发策略，旧地址会留在 Broker 上无人消费。
    /// 各传输的落地形态由传输适配器决定：
    /// RabbitMQ — Shared 为每服务一条 quorum 队列；PerInstance 为每实例一条 auto-delete classic 队列。
    /// Pulsar — Shared 为每服务一个 Shared 订阅（<c>UnsubscribeOnClose(false)</c> 保留游标）；
    /// PerInstance 为每实例独立订阅（<c>…{InstanceId}</c>，Shared，从 Latest 起收、关闭即退订）。
    /// </summary>
    public enum ConsumerTopology
    {
        /// <summary>
        /// 同服务多副本共享一条队列/订阅（RabbitMQ 轮询分派 / Pulsar Shared 订阅分摊），
        /// 地址名为 <c>{EventName}Queue.{ServiceName}</c>（Pulsar：<c>{EventName}Subscription.{ServiceName}</c>）。
        /// 同服务只执行一次由 VivConsumer 基类取 Redis 锁保证。
        /// </summary>
        Shared = 0,

        /// <summary>
        /// 每实例独占一条队列/订阅，fanout 复制 N 份，地址追加 <c>.{InstanceId}</c>。
        /// 选它时必须把 GetConsumeLockKey 覆写为返回 null：锁 Key 含 ServiceName、全副本相同，
        /// N 个副本抢同一把锁，只有一个能进业务。
        /// </summary>
        PerInstance = 1
    }
}
