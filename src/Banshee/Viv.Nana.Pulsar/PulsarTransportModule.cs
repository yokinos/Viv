using System.Runtime.CompilerServices;
using Viv.Nana.Options;
using Viv.Nana.Transport;

namespace Viv.Nana.Transport.Pulsar;

public static class PulsarTransportModule
{
    [ModuleInitializer]
    internal static void Initialize()
        => NanaTransportCatalog.Register(MqProvider.Pulsar, () => new PulsarTransportAdapter());
}
