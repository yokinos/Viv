using System.Diagnostics;
using Microsoft.Extensions.Options;
using Viv.Contracts;
using Viv.Contracts.Enums;
using Viv.Contracts.Exceptions;
using Viv.Contracts.Interface;
using Viv.Contracts.Models;
using Viv.Log;
using Viv.Nana.Options;
using Viv.Nana.Transport.Pulsar;
using Wolverine;
using Wolverine.Pulsar;

namespace Viv.Nana.Core
{
    public class NanaEventPublisher : IVivEventPublisher
    {
        /// <summary>
        /// 发布 span 的名字。与 db.query / redis.command 同形：名字是常量，是哪条事件看 event 标签，
        /// 不按调用次数分配字符串、也不制造高基数 span 名。
        /// </summary>
        private const string SpanName = "mq.publish";

        private readonly IVivContext _context;
        private readonly IMessageBus _bus;
        private readonly ILoggerContract _logger;
        private readonly MqProvider _provider;
        private readonly VivConnType _connType;
        private readonly IPulsarTenantRouter? _pulsarRouter;

        public NanaEventPublisher(
            IVivContext context,
            IMessageBus bus,
            ILoggerContract logger,
            IOptions<NanaOptions>? options = null,
            IPulsarTenantRouter? pulsarRouter = null)
        {
            _context = context;
            _bus = bus;
            _logger = logger;
            // 可选依赖：DI 注册了按 NanaOptions.Provider 走对应传输；单测手写构造（不传）回退 RabbitMQ，与改动前一致。
            // Pulsar 的路由器只在 Provider=Pulsar 时注册，RabbitMQ 宿主解析不到 → 走默认值 null。
            _provider = options?.Value.Provider ?? MqProvider.RabbitMq;
            _connType = _provider == MqProvider.Pulsar ? VivConnType.Pulsar : VivConnType.RabbitMQ;
            _pulsarRouter = pulsarRouter;
        }

        public async ValueTask<bool> PublishAsync<T>(T content, CancellationToken cancellationToken = default) where T : NanaEvent
        {
            if (content is null) return false;
            cancellationToken.ThrowIfCancellationRequested();

            var message = new NanaEnvelope<T>
            {
                Content = content,
                Context = SnapshotWithHolder(_context.GetRawSnapshot()?.Clone()),
            };

            using var activity = StartPublishSpan<T>(null);

            try
            {
                var started = Stopwatch.GetTimestamp();
                await SendCoreAsync(message, null).ConfigureAwait(false);
                NanaMetrics.RecordPublish(typeof(T).Name, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw WrapMqException($"Publish failed for {typeof(T).Name}", ex);
            }
        }

        public async ValueTask<bool> PublishEnvelopeAsync<T>(NanaEnvelope<T> envelope, CancellationToken cancellationToken = default) where T : NanaEvent
        {
            if (envelope?.Content is null) return false;
            cancellationToken.ThrowIfCancellationRequested();

            // 原样重发：不调 SnapshotWithHolder（不重新盖 holderId），投递的就是调用方递进来的那个信封
            using var activity = StartPublishSpan<T>(null);

            try
            {
                var started = Stopwatch.GetTimestamp();
                await SendCoreAsync(envelope, null).ConfigureAwait(false);
                NanaMetrics.RecordPublish(typeof(T).Name, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw WrapMqException($"Publish failed for {typeof(T).Name}", ex);
            }
        }

        public async ValueTask<bool> PublishDelayAsync<T>(TimeSpan delayTTL, T content, CancellationToken cancellationToken = default) where T : NanaEvent
        {
            if (content is null) return false;
            if (delayTTL < TimeSpan.Zero) return false;
            cancellationToken.ThrowIfCancellationRequested();

            var message = new NanaEnvelope<T>
            {
                Content = content,
                Context = SnapshotWithHolder(_context.GetRawSnapshot()?.Clone()),
                DelaySecond = delayTTL.TotalSeconds
            };

            using var activity = StartPublishSpan<T>(delayTTL);

            try
            {
                await SendCoreAsync(message, delayTTL).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw WrapMqException($"SchedulePublish failed for {typeof(T).Name}", ex);
            }
        }

        public async ValueTask<bool> PublishDelayAsync<T>(TimeSpan delayTTL, NanaEnvelope<T> envelope, CancellationToken cancellationToken = default) where T : NanaEvent
        {
            if (envelope?.Content is null) return false;
            if (delayTTL < TimeSpan.Zero) return false;
            cancellationToken.ThrowIfCancellationRequested();

            using var activity = StartPublishSpan<T>(delayTTL);

            try
            {
                await SendCoreAsync(envelope, delayTTL).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw WrapMqException($"SchedulePublish failed for {typeof(T).Name}", ex);
            }
        }

        /// <summary>
        /// 发一条发布 span。Kind 用 Producer：瀑布图上这是「我们主动往外发」，
        /// 与 Client（发出去等对方回）分得开。
        ///
        /// 父上下文取当前 span，所以 HTTP 里发的消息挂在同一条 trace 下；
        /// 没有（后台线程）时自成一条根 span。
        ///
        /// 没有监听者时返回 null，省的是每次发布白建一个 ActivityTagsCollection。
        /// </summary>
        private static Activity? StartPublishSpan<T>(TimeSpan? delay) where T : NanaEvent
        {
            if (!VivTracing.Source.HasListeners())
                return null;

            var tags = new ActivityTagsCollection { ["event"] = typeof(T).Name };

            if (delay.HasValue)
                tags["delay.ms"] = delay.Value.TotalMilliseconds;

            return VivTracing.Source.StartActivity(
                SpanName, ActivityKind.Producer, Activity.Current?.Context ?? default, tags);
        }

        private static VivContextContent SnapshotWithHolder(VivContextContent? snap)
        {
            snap ??= new VivContextContent();
            if (string.IsNullOrWhiteSpace(snap.HolderId))
            {
                snap.HolderId = VivCallContext.HolderId;
            }

            return snap;
        }

        /// <summary>
        /// 真正把信封交给 Wolverine：
        /// RabbitMQ 走按消息类型的静态路由（fanout exchange）与原生调度；
        /// Pulsar 按 <see cref="IPulsarTenantRouter"/> 从信封上下文解析物理命名空间，用
        /// <c>EndpointFor(topicPath)</c> 指定目标端点（不能走无目标的 PublishAsync，会把同一条事件扇出到所有目标），
        /// 延迟重投用 <c>DeliveryOptions.ScheduleDelay</c>（Pulsar DeliverAfter，Shared 订阅由 broker 延迟投递）。
        /// </summary>
        private async ValueTask SendCoreAsync<T>(NanaEnvelope<T> message, TimeSpan? delay) where T : NanaEvent
        {
            if (_provider == MqProvider.Pulsar)
            {
                var router = _pulsarRouter
                    ?? throw new InvalidOperationException(
                        "Provider = Pulsar 但未注入 IPulsarTenantRouter：AddVivWolverine 未完成配置");

                var target = router.Resolve(new PulsarRouteContext(typeof(T), message.Context));

                // 端点名不是 Pulsar 原生 topic 路径，而是 Wolverine 的端点 URI：
                // pulsar://persistent/{tenant}/{namespace}/{topic}（实测 6.42 的 EndpointName 就是这个形状）
                var endpointName = PulsarEndpointUri
                    .PersistentTopic(target.Tenant, target.Namespace, NanaRegister.GetPulsarTopicName(typeof(T)))
                    .ToString();
                var endpoint = _bus.EndpointFor(endpointName);

                if (delay.HasValue)
                    await endpoint.SendAsync(message, new DeliveryOptions { ScheduleDelay = delay.Value }).ConfigureAwait(false);
                else
                    await endpoint.SendAsync(message).ConfigureAwait(false);

                return;
            }

            if (delay.HasValue)
                await _bus.ScheduleAsync(message, delay.Value).ConfigureAwait(false);
            else
                await _bus.PublishAsync(message).ConfigureAwait(false);
        }

        private VivConnectionException WrapMqException(string message, Exception ex)
        {
            _logger.Error(message, ex);
            return new VivConnectionException(_connType, message, ex);
        }
    }
}
