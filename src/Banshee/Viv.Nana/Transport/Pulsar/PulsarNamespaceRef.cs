namespace Viv.Nana.Transport.Pulsar
{
    /// <summary>
    /// Pulsar 物理命名空间引用 —— <c>tenant/namespace</c> 二元组。
    ///
    /// 映射粒度是这两个维度的组合，而不是单个 Tenant：常见形态反而是「所有业务租户共用 public tenant、
    /// 按 namespace 隔离」或「全部共用一个 namespace」（与 RabbitMQ 单 vhost 等价）。
    /// </summary>
    public readonly record struct PulsarNamespaceRef(string Tenant, string Namespace)
    {
        /// <summary>拼 Pulsar 持久化 topic 全路径：<c>persistent://{tenant}/{namespace}/{topic}</c></summary>
        public string TopicPath(string topicName) => $"persistent://{Tenant}/{Namespace}/{topicName}";
    }
}
