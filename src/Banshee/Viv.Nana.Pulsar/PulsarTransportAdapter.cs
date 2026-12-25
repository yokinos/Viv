using DotPulsar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Viv.Log;
using Viv.Nana.Abstractions;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Abstractions.Transport;
using Wolverine;
using Wolverine.Pulsar;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 传输适配器 —— 把 Viv.Nana 的拓扑语义映射到 Pulsar 的 topic + subscription：
    /// <list type="bullet">
    /// <item>事件目的地：<c>persistent://{tenant}/{namespace}/{EventName}Topic</c>，
    /// tenant/namespace 由 <see cref="IPulsarTenantRouter"/> 决定（可多目标）</item>
    /// <item>每服务订阅（Shared）：subscription <c>{EventName}Subscription.{ServiceName}</c>，type=Shared，
    /// 每服务各一个订阅 → 各收一份（等价 Rabbit fanout + 每服务队列）；同服务多副本共享订阅 → 竞争消费</item>
    /// <item>PerInstance：每实例独立订阅 <c>...{Service}.{InstanceId}</c>，Shared，关闭即退订（等价 auto-delete 队列），
    /// 从 Latest 起收（新实例只收之后的）</item>
    /// <item>PrefetchCount → ReceiverQueueSize；MaximumParallelMessages → 端点并行度；
    /// ConsumerCount 在 Pulsar 无对应语义（Shared 订阅靠多实例分摊），适配器 Listen 启动期直接抛</item>
    /// <item>延迟重投：Wolverine <c>ScheduleAsync</c> 写入 DeliverAfter 头，Shared 订阅由 broker 延迟投递</item>
    /// </list>
    ///
    /// 未接原生 Retry/DLQ：失败策略沿用全局 <c>RetryWithCooldown + MoveToErrorQueue</c>。
    /// 注意 Wolverine Pulsar 文档：端点配置了原生 RetryLetterQueueing / DeadLetterQueueing / UseNativeRedelivery
    /// 时由原生机制接管、全局策略不生效；且 MoveToErrorQueue 在未配原生 DLQ 主题或消息存储时只记日志后丢消息。
    /// 上线前需在有真实 broker 的环境核对失败路径（见 Phase 0 遗留验证项）。
    /// </summary>
    internal sealed class PulsarTransportAdapter : INanaTransport
    {
        private IPulsarTenantRouter? _router;

        public MqProvider Provider => MqProvider.Pulsar;

        public string HealthCheckName => "pulsar";

        public void RegisterServices(IServiceCollection services, NanaOptions options)
        {
            PulsarTopology.ValidateOptions(options.Pulsar);
            var pulsarRouter = PulsarTenantRouterFactory.Create(options);
            PulsarTopology.ValidateTargets(pulsarRouter.AllTargets, nameof(IPulsarTenantRouter));
            services.AddSingleton(pulsarRouter);
            services.AddSingleton<INanaEnvelopeSender>(sp =>
                new PulsarEnvelopeSender(sp.GetRequiredService<IPulsarTenantRouter>()));
            services.AddSingleton<IHostedService>(sp => new PulsarNamespaceStartupValidator(
                options,
                pulsarRouter,
                sp.GetService<ILoggerContract>()));
        }

        public void Configure(WolverineOptions opts, NanaOptions options)
        {
            PulsarTopology.ValidateOptions(options.Pulsar);
            var pulsar = options.Pulsar;

            opts.UsePulsar(c =>
            {
                c.ServiceUrl(new Uri(pulsar.ServiceUrl));
                if (!string.IsNullOrWhiteSpace(pulsar.AuthToken))
                    c.Authentication(AuthenticationFactory.Token(pulsar.AuthToken));
            });

            var router = PulsarTenantRouterFactory.Create(options);
            PulsarTopology.ValidateTargets(router.AllTargets, nameof(IPulsarTenantRouter));
            _router = router;
        }

        public string Listen(WolverineOptions opts, NanaOptions options, Type consumerType, Type eventType, NanaConsumerAttribute? attr)
        {
            var router = _router
                ?? throw new InvalidOperationException("PulsarTransportAdapter.Configure 尚未调用");

            // Pulsar 没有多监听器概念（Shared 订阅由多实例分摊、单实例并发用 MaximumParallelMessages 控制）：
            // 配了 ConsumerCount 不会生效，启动期直接说死，不静默忽略
            if (attr?.ConsumerCount > 0)
                throw new InvalidOperationException($"{consumerType.Name} 的 [NanaConsumer] 指定了 ConsumerCount，但 Pulsar 传输没有多监听器概念：并发由多实例共享订阅 + MaximumParallelMessages 控制，请去掉 ConsumerCount 或改用 RabbitMQ。");

            var perInstance = attr?.Topology == ConsumerTopology.PerInstance;
            var topicName = PulsarNaming.GetTopicName(eventType);
            var subscriptionName = PulsarNaming.GetSubscriptionName(eventType, NanaNaming.CurrentServiceName, perInstance);
            var prefetch = attr?.PrefetchCount > 0 ? attr.PrefetchCount : NanaConsumerAttribute.DefaultPrefetchCount;

            foreach (var target in router.AllTargets)
            {
                var listener = opts.ListenToPulsarTopic(target.TopicPath(topicName))
                    .SubscriptionName(subscriptionName)
                    .SubscriptionType(SubscriptionType.Shared)
                    // Shared（每服务持久订阅）：停止时保留订阅与游标，断线期间消息留 backlog；
                    // PerInstance（每实例临时订阅）：关闭即退订，对应 Rabbit auto-delete 队列，新实例只收之后的消息。
                    .UnsubscribeOnClose(!perInstance);

                if (perInstance)
                {
                    listener.SubscriptionInitialPosition(SubscriptionInitialPosition.Latest);
                    // 广播单实例必须单并行，否则单订阅上的消息顺序被打乱
                    listener.MaximumParallelMessages(1);
                }
                else if (attr?.MaximumParallelMessages > 0)
                {
                    listener.MaximumParallelMessages(attr.MaximumParallelMessages);
                }

                listener.ReceiverQueueSize(prefetch);
            }

            return subscriptionName;
        }

        public void Publish(WolverineOptions opts, NanaOptions options, Type eventType)
        {
            var router = _router
                ?? throw new InvalidOperationException("PulsarTransportAdapter.Configure 尚未调用");

            var envelopeType = typeof(NanaEnvelope<>).MakeGenericType(eventType);
            var topicName = PulsarNaming.GetTopicName(eventType);

            // 每个目标命名空间各注册一个发送端点（Pulsar 端点默认名 = topic 全路径）。
            // 实际发到哪个由 NanaEventPublisher 按 IPulsarTenantRouter 解析后用 bus.EndpointFor(topicPath) 指定；
            // 不能走无目标的 bus.PublishAsync —— 那会把同一条事件扇出到所有已注册目标。
            foreach (var target in router.AllTargets)
            {
                opts.PublishMessage(envelopeType).ToPulsarTopic(target.TopicPath(topicName));
            }
        }

        public IHealthCheck CreateHealthCheck(NanaOptions options) => new PulsarHealthCheck(options);
    }
}
