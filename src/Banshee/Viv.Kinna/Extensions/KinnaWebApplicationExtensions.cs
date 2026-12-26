using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Viv.Kinna.Connections;

namespace Viv.Kinna.Extensions
{
    /// <summary>
    /// 端点挂载：按本进程通过 <c>AddKinna&lt;THub&gt;()</c> 注册过的 Hub 清单，逐个调用各传输
    /// 提供的 <see cref="IKinnaEndpointMapper"/>。Add 阶段和 Map 阶段读同一份清单，
    /// 不会出现「加了 Hub 只调了 AddKinna 忘了挂端点」的静默漏配。
    ///
    /// <para>是否真的映射仍由各传输按配置决定：<c>EnableSignalR=false</c> 时 SignalR 不映射，
    /// <c>WebSocketPath</c> 为空时原生 WebSocket 不映射。</para>
    /// </summary>
    public static class KinnaWebApplicationExtensions
    {
        /// <summary>映射所有已通过 AddKinna&lt;THub&gt;() 注册的 Hub 的全部传输端点。</summary>
        public static WebApplication MapKinnaHubs(this WebApplication app)
        {
            var catalog = app.Services.GetRequiredService<IKinnaHubCatalog>();
            var mappers = app.Services.GetServices<IKinnaEndpointMapper>().ToList();

            foreach (var hubType in catalog.HubTypes)
            {
                foreach (var mapper in mappers)
                {
                    mapper.Map(app, hubType);
                }
            }

            return app;
        }
    }
}
