using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Viv.Kinna.Connections;
using Viv.Kinna.Options;

namespace Viv.Kinna.WebSockets
{
    /// <summary>
    /// 原生 WebSocket 传输的接入点：登记连接注册表与发送器接入口。
    /// 与 <c>AddKinnaSignalR&lt;THub&gt;()</c> 并列，由宿主显式调用 —— 不再靠
    /// <c>ModuleInitializer</c> + 程序集名反射自动加载，核心也不需要知道这个模块存在。
    ///
    /// <para>注册顺序：应在 <c>AddKinnaSignalR</c> 之后调用。本传输是发送链的最外层
    /// （按连接表分流：本机原生连接走队列，其余转给内层 SignalR / 空实现）。</para>
    /// </summary>
    public static class KinnaWebSocketServiceCollectionExtensions
    {
        /// <summary>为 <typeparamref name="THub"/> 接入原生 WebSocket 传输。</summary>
        public static IServiceCollection AddKinnaWebSockets<THub>(this IServiceCollection services) where THub : class
        {
            services.TryAddSingleton(sp =>
            {
                var options = sp.GetRequiredService<IKinnaHubOptions<THub>>().Options;
                return new KinnaWebSocketRegistry<THub>(
                    options.WebSocketQueueCapacity,
                    new KinnaWebSocketTimeouts(
                        options.WebSocketCloseTimeout,
                        options.WebSocketTerminateGrace,
                        options.WebSocketShutdownGrace),
                    sp.GetService<TimeProvider>());
            });

            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IKinnaTransport<THub>, WebSocketKinnaTransport<THub>>());

            // 核心的 MapKinnaHubs() 通过映射器遍历已注册 Hub，统一挂原生 WebSocket 端点
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IKinnaEndpointMapper, WebSocketKinnaEndpointMapper>());

            return services;
        }
    }

    /// <summary>原生 WebSocket 传输的发送器接入口：包住内层发送器，负责分流。</summary>
    internal sealed class WebSocketKinnaTransport<THub> : IKinnaTransport<THub> where THub : class
    {
        public IKinnaClientSender CreateSender(IServiceProvider services, KinnaOptions options, IKinnaClientSender inner)
            => new CompositeKinnaClientSender<THub>(
                services.GetRequiredService<KinnaWebSocketRegistry<THub>>(),
                inner,
                options.EnableSignalR);
    }
}
