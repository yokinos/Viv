using Viv.Nana.Abstractions;

namespace Viv.Nana.RabbitMq
{
    /// <summary>
    /// RabbitMQ 地址命名规则 —— 发布方 / 消费方 / 跨服务队列名必须一致，这里是「一次执行一次广播」契约的静态锚点。
    /// 传输无关的部件（事件基名 / 服务名 / 实例标识）取自 <see cref="NanaNaming"/>。
    /// </summary>
    public static class RabbitMqNaming
    {
        /// <summary>
        /// 生成队列名：{EventName}Queue（去 Event 后缀）
        /// TestApexEvent → TestApexQueue
        /// </summary>
        public static string GetQueueName(Type messageType) => $"{NanaNaming.GetEventBaseName(messageType)}Queue";

        /// <summary>
        /// 生成交换机名：{EventName}Exchange（fanout 广播，发布订阅语义）
        /// TestApexEvent → TestApexExchange
        /// </summary>
        public static string GetExchangeName(Type messageType) => $"{NanaNaming.GetEventBaseName(messageType)}Exchange";

        /// <summary>
        /// 生成消费方队列名。默认 <c>{EventName}Queue.{ServiceName}</c>，同服务多实例共享、竞争消费；
        /// broadcast 时追加 <c>.{InstanceId}</c>，每实例一条，fanout 复制 N 份。
        /// </summary>
        /// <param name="instanceId">null = 用 <see cref="NanaNaming.InstanceId"/>；显式传入是为了让名字生成可单测</param>
        public static string GetConsumerQueueName(Type messageType, string serviceName, bool broadcast = false, string? instanceId = null)
        {
            var baseName = $"{GetQueueName(messageType)}.{serviceName}";
            if (!broadcast) return baseName;

            var id = string.IsNullOrWhiteSpace(instanceId) ? NanaNaming.InstanceId : NanaNaming.NormalizeInstanceId(instanceId);
            return $"{baseName}.{id}";
        }
    }
}
