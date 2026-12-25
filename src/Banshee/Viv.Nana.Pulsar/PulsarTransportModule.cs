using System.Runtime.CompilerServices;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Abstractions.Transport;

namespace Viv.Nana.Pulsar;

public static class PulsarTransportModule
{
    [ModuleInitializer]
    internal static void Initialize()
        => NanaTransportCatalog.Register(MqProvider.Pulsar, () => new PulsarTransportAdapter());
}
