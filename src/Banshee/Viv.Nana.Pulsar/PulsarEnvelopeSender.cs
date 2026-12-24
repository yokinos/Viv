using Viv.Contracts.Models;
using Viv.Nana.Transport;
using Wolverine;
using Wolverine.Pulsar;

namespace Viv.Nana.Transport.Pulsar
{
    /// <summary>
    /// Pulsar 发布：按信封上下文解析物理命名空间，用 EndpointFor 指定目标端点。
    /// 不能走无目标的 PublishAsync，否则同一条事件会扇出到所有已注册目标。
    /// </summary>
    public sealed class PulsarEnvelopeSender : INanaEnvelopeSender
    {
        private readonly IPulsarTenantRouter _router;

        public PulsarEnvelopeSender(IPulsarTenantRouter router) => _router = router;

        public async ValueTask SendAsync<T>(IMessageBus bus, NanaEnvelope<T> envelope, TimeSpan? delay) where T : NanaEvent
        {
            var target = _router.Resolve(new PulsarRouteContext(typeof(T), envelope.Context));
            var endpointName = PulsarEndpointUri
                .PersistentTopic(target.Tenant, target.Namespace, NanaRegister.GetPulsarTopicName(typeof(T)))
                .ToString();
            var endpoint = bus.EndpointFor(endpointName);

            if (delay.HasValue)
                await endpoint.SendAsync(envelope, new DeliveryOptions { ScheduleDelay = delay.Value }).ConfigureAwait(false);
            else
                await endpoint.SendAsync(envelope).ConfigureAwait(false);
        }
    }
}
