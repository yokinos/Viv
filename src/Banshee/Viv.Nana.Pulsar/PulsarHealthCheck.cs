using System.Buffers;
using System.Threading;
using System.Threading.Tasks;
using DotPulsar;
using DotPulsar.Abstractions;
using DotPulsar.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 连通性检查：建一个独立的 DotPulsar 客户端，在探针 topic 上创建一个 producer（一次真握手），
    /// 成功即健康，用完立刻释放。与 <see cref="RabbitMqHealthCheck"/> 同姿态：
    /// 不复用 Wolverine 的内部连接、每次新建短连接、打 ready 不打 live、只回结论不抛异常。
    /// </summary>
    public sealed class PulsarHealthCheck : IHealthCheck
    {
        private const string ProbeTopic = "viv-nana-health-check";

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

        private readonly NanaOptions _options;

        public PulsarHealthCheck(NanaOptions options)
        {
            _options = options;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            var pulsar = _options.Pulsar;
            if (pulsar is null || string.IsNullOrWhiteSpace(pulsar.ServiceUrl))
                return HealthCheckResult.Unhealthy("Pulsar 未配置 ServiceUrl");

            IPulsarClient? client = null;
            IProducer<ReadOnlySequence<byte>>? producer = null;

            try
            {
                var builder = PulsarClient.Builder().ServiceUrl(new Uri(pulsar.ServiceUrl));
                if (!string.IsNullOrWhiteSpace(pulsar.AuthToken))
                    builder = builder.Authentication(AuthenticationFactory.Token(pulsar.AuthToken));

                client = builder.Build();

                var topic = new PulsarNamespaceRef(pulsar.Tenant, pulsar.Namespace).TopicPath(ProbeTopic);

                // DotPulsar 的 CreateProducer 是同步阻塞的（内部有自己的重试等待），放进 Task.Run 再用
                // WaitAsync 卡 3 秒：探活不能被一条连不上的 TCP 拖住整个 /health
                producer = await Task.Run(
                        () => client.CreateProducer(new ProducerOptions<ReadOnlySequence<byte>>(topic, Schema.ByteSequence)),
                        cancellationToken)
                    .WaitAsync(Timeout, cancellationToken)
                    .ConfigureAwait(false);

                // CreateProducer 本身不保证已连上 broker（实测连 127.0.0.1:1 也会立即返回），
                // 必须再等状态进入 Connected —— 这才是「真握手成功」的判据
                var stateChange = await producer
                    .StateChangedTo(ProducerState.Connected, Timeout, cancellationToken)
                    .ConfigureAwait(false);
                var state = stateChange.ProducerState;

                return state == ProducerState.Connected
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy($"Pulsar 生产者未就绪：{state}");
            }
            catch (Exception ex)
            {
                // 与其它健康检查一致：抛出去整个 /health 变 500 反而看不出是哪一项挂了
                return HealthCheckResult.Unhealthy("Pulsar 不可达", ex);
            }
            finally
            {
                if (producer is not null)
                {
                    try
                    {
                        if (producer is IAsyncDisposable producerAsync)
                            await producerAsync.DisposeAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        // 收尾失败不影响结论
                    }
                }

                if (client is not null)
                {
                    try
                    {
                        if (client is IAsyncDisposable clientAsync)
                            await clientAsync.DisposeAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        // 收尾失败不影响结论
                    }
                }
            }
        }
    }
}
