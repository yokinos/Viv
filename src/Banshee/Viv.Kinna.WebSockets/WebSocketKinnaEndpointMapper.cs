using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Builder;
using Viv.Kinna.Connections;

namespace Viv.Kinna.WebSockets
{
    /// <summary>
    /// 把已注册 Hub 映射到原生 WebSocket 端点。
    /// <c>WebSocketPath</c> 为空时 <see cref="KinnaWebSocketApplicationExtensions.MapKinnaWebSocket{THub}"/>
    /// 自己会跳过，这里不重复判断。
    /// </summary>
    internal sealed class WebSocketKinnaEndpointMapper : IKinnaEndpointMapper
    {
        private static readonly MethodInfo MapCoreMethod = typeof(WebSocketKinnaEndpointMapper)
            .GetMethod(nameof(MapCore), BindingFlags.NonPublic | BindingFlags.Static)!;

        public void Map(WebApplication app, Type hubType)
        {
            try
            {
                MapCoreMethod.MakeGenericMethod(hubType).Invoke(null, [app]);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            }
        }

        private static void MapCore<THub>(WebApplication app) where THub : class
            => app.MapKinnaWebSocket<THub>();
    }
}
