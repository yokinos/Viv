using MagicOnion;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;

namespace Viv.Apex.Proxy.Contracts
{
    /// <summary>
    /// Apex 租户查询契约（MagicOnion：接口即 IDL）。
    /// 定时任务（Coser 的 TenantForeachBase）靠它分页遍历全部租户，不把 AtTenant 抄一份到别的服务。
    /// </summary>
    public interface IApexTenantQueryService : IService<IApexTenantQueryService>
    {
        /// <summary>分页取租户（未删除，按 Id 升序）。</summary>
        UnaryResult<GetTenantPageReply> GetTenantPageAsync(GetTenantPageRequest request);
    }
}
