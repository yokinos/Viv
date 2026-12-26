namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 本进程注册过的 Hub 清单（每次 <c>AddKinna&lt;THub&gt;()</c> 追加一项）。
    /// 端点映射（<c>MapKinnaHubs()</c>）与启动校验都读这份清单，
    /// 避免「Add 了没 Map」或「Map 了没 Add」靠两处手写对齐。
    /// </summary>
    public interface IKinnaHubCatalog
    {
        IReadOnlyList<Type> HubTypes { get; }
    }
}
