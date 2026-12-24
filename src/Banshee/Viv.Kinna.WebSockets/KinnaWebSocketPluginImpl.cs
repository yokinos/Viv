using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Viv.Kinna.Connections;

namespace Viv.Kinna.WebSockets;

internal sealed class KinnaWebSocketPluginImpl : IKinnaWebSocketPlugin
{
    public void AddServices<THub>(IServiceCollection services) where THub : Hub
    {
        services.TryAddSingleton<KinnaWebSocketRegistry<THub>>(sp =>
        {
            var options = sp.GetRequiredService<KinnaHubSetup<THub>>().Options;
            return new KinnaWebSocketRegistry<THub>(
                options.WebSocketQueueCapacity,
                new KinnaWebSocketTimeouts(
                    options.WebSocketCloseTimeout,
                    options.WebSocketTerminateGrace,
                    options.WebSocketShutdownGrace),
                sp.GetService<TimeProvider>());
        });
    }

    public IKinnaClientSender CreateSender<THub>(IServiceProvider services, IKinnaClientSender signalr, bool enableSignalR)
        where THub : Hub
        => new CompositeKinnaClientSender<THub>(
            services.GetRequiredService<KinnaWebSocketRegistry<THub>>(),
            signalr,
            enableSignalR);
}

public static class KinnaWebSockets
{
    [ModuleInitializer]
    internal static void Initialize()
        => KinnaWebSocketPlugin.Current = new KinnaWebSocketPluginImpl();
}
