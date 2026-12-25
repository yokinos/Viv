using Viv.Nana.Abstractions;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 地址命名规则 —— 发布方 / 消费方 / 跨服务订阅名必须一致。
    /// 传输无关的部件（事件基名 / 服务名 / 实例标识）取自 <see cref="NanaNaming"/>。
    /// </summary>
    public static class PulsarNaming
    {
        /// <summary>
        /// Pulsar topic 名：<c>{EventName}Topic</c>（去 Event 后缀）。完整路径由
        /// <see cref="PulsarNamespaceRef.TopicPath"/> 拼成 <c>persistent://{tenant}/{namespace}/{topic}</c>。
        /// </summary>
        public static string GetTopicName(Type messageType) => $"{NanaNaming.GetEventBaseName(messageType)}Topic";

        /// <summary>
        /// Pulsar 订阅名。默认 <c>{EventName}Subscription.{ServiceName}</c>（Shared 订阅，同服务多副本竞争消费）；
        /// perInstance 时追加 <c>.{InstanceId}</c>，每实例一条独立订阅，fanout 复制 N 份。
        /// </summary>
        /// <param name="instanceId">null = 用 <see cref="NanaNaming.InstanceId"/>；显式传入是为了让名字生成可单测</param>
        public static string GetSubscriptionName(Type messageType, string serviceName, bool perInstance = false, string? instanceId = null)
        {
            var baseName = $"{NanaNaming.GetEventBaseName(messageType)}Subscription.{serviceName}";
            if (!perInstance) return baseName;

            var id = string.IsNullOrWhiteSpace(instanceId) ? NanaNaming.InstanceId : NanaNaming.NormalizeInstanceId(instanceId);
            return $"{baseName}.{id}";
        }
    }
}
