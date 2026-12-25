using System.Collections.Concurrent;
using Viv.Nana.Abstractions;

namespace Viv.Nana.Tests.IntegrationProbe
{
    /// <summary>
    /// 集成测试专用消费者：只做一件事 —— 记下收到的载荷与租户上下文，供断言。
    /// 放在独立命名空间，集成测试的 ConsumerTypes 过滤只扫到它一个，不把其它测试消费者带进来。
    /// RabbitMQ / Pulsar 两条真 broker 链路共用。
    /// </summary>
    public sealed class NanaProbeConsumer : VivConsumer<TestApexEvent>
    {
        public static readonly ConcurrentQueue<(string Payload, long SubjectId)> Received = new();

        public NanaProbeConsumer(VivConsumerDependency dependency) : base(dependency) { }

        public override Task<SubscribeResult> ReceiveMessageAsync(NanaEnvelope<TestApexEvent> envelope, CancellationToken cancellationToken = default)
        {
            Received.Enqueue((envelope.Content?.Payload ?? string.Empty, envelope.Context?.SubjectId ?? 0));
            return Task.FromResult(SubscribeResult.Success());
        }
    }
}
