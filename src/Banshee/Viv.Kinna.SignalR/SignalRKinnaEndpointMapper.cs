using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.Connections;

namespace Viv.Kinna.SignalR
{
    /// <summary>
    /// 把已注册 Hub 映射到 SignalR 端点。只处理真正继承 <see cref="Hub"/> 的类型：
    /// 只跑原生 WebSocket 时 <c>THub</c> 可以是任意 class，这种类型跳过。
    /// </summary>
    internal sealed class SignalRKinnaEndpointMapper : IKinnaEndpointMapper
    {
        private static readonly MethodInfo MapCoreMethod = typeof(SignalRKinnaEndpointMapper)
            .GetMethod(nameof(MapCore), BindingFlags.NonPublic | BindingFlags.Static)!;

        public void Map(WebApplication app, Type hubType)
        {
            if (!typeof(Hub).IsAssignableFrom(hubType))
            {
                return;
            }

            try
            {
                MapCoreMethod.MakeGenericMethod(hubType).Invoke(null, [app]);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            }
        }

        private static void MapCore<THub>(WebApplication app) where THub : Hub
            => app.MapKinnaHub<THub>();
    }
}
