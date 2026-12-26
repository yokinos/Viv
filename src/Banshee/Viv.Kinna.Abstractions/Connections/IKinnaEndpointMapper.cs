using Microsoft.AspNetCore.Builder;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 传输模块提供的端点映射器：核心的 <c>MapKinnaHubs()</c> 遍历 <see cref="IKinnaHubCatalog"/>
    /// 时，对每个 Hub 调用所有已注册的映射器。每个传输只映射自己认识的 Hub 类型
    /// （SignalR 只映射 <c>Hub</c> 子类，原生 WebSocket 不限）。
    /// </summary>
    public interface IKinnaEndpointMapper
    {
        void Map(WebApplication app, Type hubType);
    }
}
