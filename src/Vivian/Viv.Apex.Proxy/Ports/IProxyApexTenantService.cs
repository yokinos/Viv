using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;

namespace Viv.Apex.Proxy.Ports
{
    /// <summary>
    /// Apex 租户查询的远程入口（业务端口）。地址、签名头都在实现里。
    /// 保留这一层是为了让业务层只看见 <see cref="Task{T}"/> 与普通 DTO，
    /// 不把 MagicOnion 的 <c>UnaryResult</c> 与 MessagePack 特性漏进领域代码。
    /// </summary>
    public interface IProxyApexTenantService
    {
        /// <summary>分页取租户。失败先记日志再抛，由调用方决定重试还是终止</summary>
        Task<TenantPage> GetTenantPageAsync(TenantPageRequest request, CancellationToken cancellationToken = default);
    }
}
