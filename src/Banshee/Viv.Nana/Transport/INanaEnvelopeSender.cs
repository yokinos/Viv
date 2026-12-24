using Viv.Contracts.Models;
using Wolverine;

namespace Viv.Nana.Transport
{
    /// <summary>
    /// 把信封交给当前 MQ。RabbitMQ 走静态 fanout 路由；Pulsar 按租户路由指定 topic 端点。
    /// 发布器只依赖本接口，具体传输实现落在子模块。
    /// </summary>
    public interface INanaEnvelopeSender
    {
        ValueTask SendAsync<T>(IMessageBus bus, NanaEnvelope<T> envelope, TimeSpan? delay) where T : NanaEvent;
    }
}
