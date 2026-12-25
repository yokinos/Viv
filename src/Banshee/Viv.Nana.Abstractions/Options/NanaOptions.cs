using Viv.Delusion.Magic;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Nana.Abstractions.Options
{
    public class NanaOptions
    {
        /// <summary>
        /// 总开关。<c>false</c> = 消息发布订阅与 Saga 都不装，此时 Outbox 的投递器会因缺 MQ 直接报错。
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// MQ 传输选择。默认 <see cref="MqProvider.RabbitMq"/>；
        /// 选 Pulsar 时读 <see cref="Pulsar"/> 子节，选 RabbitMq 时读 <see cref="RabbitMq"/>。
        /// </summary>
        public MqProvider Provider { get; set; } = MqProvider.RabbitMq;

        /// <summary>
        /// RabbitMQ 连接配置（<see cref="Provider"/> = RabbitMq 时生效）
        /// </summary>
        public RabbitMqOptions RabbitMq { get; set; } = new();

        /// <summary>
        /// Pulsar 连接与多租户路由配置（<see cref="Provider"/> = Pulsar 时生效）
        /// </summary>
        public PulsarOptions Pulsar { get; set; } = new();

        /// <summary>
        /// 消费失败后的重试次数
        /// </summary>
        public int RetryCount { get; set; } = 3;

        /// <summary>
        /// 实例标识，<see cref="ConsumerTopology.PerInstance"/> 队列/订阅名的最后一段。
        /// </summary>
        public string? InstanceId { get; set; }

        /// <summary>
        /// 要注册的消费者类型
        /// </summary>
        public List<FilterTypeOptions> ConsumerTypes { get; set; } = [];

        /// <summary>
        /// Saga 持久化数据库类型（PostgreSQL / SqlServer）
        /// </summary>
        public DatabaseSourceType SagaDatabaseSource { get; set; } = DatabaseSourceType.PostgreSQL;

        /// <summary>
        /// Saga 持久化数据库连接字符串（不配则不启用 Saga）
        /// </summary>
        public string? SagaConnectionString { get; set; }
    }

    public enum MqProvider
    {
        RabbitMq = 0,
        Pulsar = 1
    }
}
