using Viv.Kinna.Options;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 传输的发送器接入口。每个传输模块（SignalR / 原生 WebSocket / 未来的其它传输）实现一个，
    /// 在各自的 <c>AddKinnaXxx&lt;THub&gt;()</c> 里登记；核心装配会话时按注册顺序把它们串成一条链。
    ///
    /// <para><paramref name="inner"/> 是链中已有的发送器（链尾是空实现）。外层负责「自己认识的连接走自己，
    /// 其余转给 inner」：原生 WebSocket 是最后包上去的那层（按连接表判断归属，不认识的全转给 SignalR），
    /// 所以宿主注册顺序应是 <c>AddKinnaSignalR</c> 在前、<c>AddKinnaWebSockets</c> 在后。</para>
    /// </summary>
    public interface IKinnaTransport<THub> where THub : class
    {
        /// <param name="services">宿主容器（传输可从里面取自己需要的依赖，如 <c>IHubContext&lt;THub&gt;</c>）</param>
        /// <param name="options">本 Hub 的最终配置（已合并配置项与代码回调）</param>
        /// <param name="inner">链中已有的发送器</param>
        IKinnaClientSender CreateSender(IServiceProvider services, KinnaOptions options, IKinnaClientSender inner);
    }
}
