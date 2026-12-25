using Wolverine;

namespace Viv.Nana.Abstractions.Transport
{
    /// <summary>
    /// 默认信封发送器：走 Wolverine 按消息类型的静态路由，延迟用原生调度。
    /// 没有传输专属路由的传输（当前是 RabbitMQ）直接用它；
    /// 需要按租户解析目标端点的传输（Pulsar）在子模块里自己实现 <see cref="INanaEnvelopeSender"/>。
    /// </summary>
    public sealed class DefaultEnvelopeSender : INanaEnvelopeSender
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
