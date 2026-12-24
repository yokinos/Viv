using Wolverine;

namespace Viv.Nana.Transport
{
    /// <summary>RabbitMQ 发布：按消息类型的静态路由与原生调度。</summary>
    public sealed class RabbitMqEnvelopeSender : INanaEnvelopeSender
    {
        public async ValueTask SendAsync<T>(IMessageBus bus, NanaEnvelope<T> envelope, TimeSpan? delay) where T : NanaEvent
        {
            if (delay.HasValue)
                await bus.ScheduleAsync(envelope, delay.Value).ConfigureAwait(false);
            else
                await bus.PublishAsync(envelope).ConfigureAwait(false);
        }
    }
}
