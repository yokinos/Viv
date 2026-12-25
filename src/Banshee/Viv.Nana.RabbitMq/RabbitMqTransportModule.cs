using System.Runtime.CompilerServices;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Abstractions.Transport;

namespace Viv.Nana.RabbitMq;

public static class RabbitMqTransportModule
{
    [ModuleInitializer]
    internal static void Initialize() => NanaTransportCatalog.Register(MqProvider.RabbitMq, () => new RabbitMqTransportAdapter());
}
