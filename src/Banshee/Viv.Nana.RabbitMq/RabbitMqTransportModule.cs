using System.Runtime.CompilerServices;
using Viv.Nana.Options;
using Viv.Nana.Transport;

namespace Viv.Nana.Transport.RabbitMq;

public static class RabbitMqTransportModule
{
    [ModuleInitializer]
    internal static void Initialize()
        => NanaTransportCatalog.Register(MqProvider.RabbitMq, () => new RabbitMqTransportAdapter());
}
