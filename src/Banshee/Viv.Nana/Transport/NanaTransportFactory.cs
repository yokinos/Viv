using Viv.Nana.Options;
using Viv.Nana.Transport.Pulsar;
using Viv.Nana.Transport.RabbitMq;

namespace Viv.Nana.Transport
{
    /// <summary>按 <see cref="NanaOptions.Provider"/> 选传输适配器；未知取值启动期抛</summary>
    internal static class NanaTransportFactory
    {
        public static INanaTransport Create(NanaOptions options)
        {
            return options.Provider switch
            {
                MqProvider.RabbitMq => new RabbitMqTransportAdapter(),
                MqProvider.Pulsar => new PulsarTransportAdapter(),
                _ => throw new NotSupportedException($"不支持的 MQ 传输：{options.Provider}")
            };
        }
    }
}
