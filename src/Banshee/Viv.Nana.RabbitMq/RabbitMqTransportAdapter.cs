using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Viv.Nana.Abstractions;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Abstractions.Transport;
using Wolverine;
using Wolverine.RabbitMQ;
using Wolverine.RabbitMQ.Internal;

namespace Viv.Nana.RabbitMq
{
    /// <summary>
    /// RabbitMQ 传输适配器 —— 原 AddVivWolverine 里 RabbitMQ 专属逻辑原样搬入，行为逐字一致：
    /// <list type="bullet">
    /// <item>连接：<c>UseRabbitMq(uri)</c> + <c>AutoProvision</c>（由 URI 内部构建 ConnectionFactory）</item>
    /// <item>拓扑：事件 → fanout exchange；每服务队列绑定 exchange；
    /// PerInstance 每实例一条 auto-delete classic 队列，默认 Shared 为 quorum 持久队列</item>
    /// <item>队列参数：直接写 <c>RabbitMqQueue</c>（官方包 fluent 是空壳，6.42.0 实测调用不抛但属性不变，必须直写）</item>
    /// </list>
    /// </summary>
    internal sealed class RabbitMqTransportAdapter : INanaTransport
    {
        private RabbitMqTransportExpression? _transport;

        public MqProvider Provider => MqProvider.RabbitMq;

        public string HealthCheckName => "rabbitmq";

        public void RegisterServices(IServiceCollection services, NanaOptions options)
            => services.AddSingleton<INanaEnvelopeSender, DefaultEnvelopeSender>();

        public void Configure(WolverineOptions opts, NanaOptions options)
        {
            var rabbit = options.RabbitMq ?? new RabbitMqOptions();
            _transport = opts.UseRabbitMq(rabbit.BuildUri()).AutoProvision();
        }

        public string Listen(WolverineOptions opts, NanaOptions options, Type consumerType, Type eventType, NanaConsumerAttribute? attr)
        {
            var transport = _transport
                ?? throw new InvalidOperationException("RabbitMqTransportAdapter.Configure 尚未调用");

            var broadcast = attr?.Topology == ConsumerTopology.PerInstance;

            var exchangeName = RabbitMqNaming.GetExchangeName(eventType);
            var queueName = RabbitMqNaming.GetConsumerQueueName(eventType, NanaNaming.CurrentServiceName, broadcast);

            var listener = opts.ListenToRabbitQueue(queueName);
            transport.BindExchange(exchangeName, ExchangeType.Fanout).ToQueue(queueName);

            // 消费并发/预取调优：直接写 RabbitMqQueue 属性。
            // 官方包的 fluent PreFetchCount/ListenerCount/QueueType/MaximumParallelMessages 都是空壳
            // （6.42.0 实测：调用不抛异常，队列属性不变），必须直写。
            if (listener.Endpoint is RabbitMqQueue queue)
            {
                if (broadcast)
                {
                    // quorum 要求 durable / 非 exclusive / 非 auto-delete，与实例回收互斥
                    queue.QueueType = QueueType.classic;
                    queue.IsDurable = false;
                    queue.AutoDelete = true;
                    queue.ListenerCount = 1;
                    // Wolverine 默认并行度 12，不设成 1 的话队列再 FIFO 也会被打乱
                    queue.MaxDegreeOfParallelism = 1;
                    // 预取不影响单并行派发的顺序，照常可调
                    queue.PreFetchCount = attr!.PrefetchCount > 0 ? attr.PrefetchCount : NanaConsumerAttribute.DefaultPrefetchCount;
                }
                else
                {
                    // 默认：prefetch=20（比 Wolverine 原生 100 更低的重投放大）、队列 Quorum（多副本防丢消息）；
                    // ConsumerCount/MaximumParallelMessages 由 [NanaConsumer] 特性显式指定。
                    queue.PreFetchCount = attr?.PrefetchCount > 0 ? attr.PrefetchCount : NanaConsumerAttribute.DefaultPrefetchCount;
                    queue.QueueType = QueueType.quorum;
                    if (attr?.ConsumerCount > 0) queue.ListenerCount = attr.ConsumerCount;
                    if (attr?.MaximumParallelMessages > 0) queue.MaxDegreeOfParallelism = attr.MaximumParallelMessages;
                }
            }

            return queueName;
        }

        public void Publish(WolverineOptions opts, NanaOptions options, Type eventType)
        {
            var transport = _transport
                ?? throw new InvalidOperationException("RabbitMqTransportAdapter.Configure 尚未调用");

            // 所有 NanaEnvelope<T> → {EventName}Exchange（fanout 交换机）
            // 发布侧同样显式声明 fanout 类型，与消费侧 BindExchange 一致（避免 406 PRECONDITION_FAILED）
            var exchangeName = RabbitMqNaming.GetExchangeName(eventType);
            var envelopeType = typeof(NanaEnvelope<>).MakeGenericType(eventType);

            transport.DeclareExchange(exchangeName, ex => ex.ExchangeType = ExchangeType.Fanout);
            opts.PublishMessage(envelopeType).ToRabbitExchange(exchangeName);
        }

        public IHealthCheck CreateHealthCheck(NanaOptions options) => new RabbitMqHealthCheck(options);
    }
}
