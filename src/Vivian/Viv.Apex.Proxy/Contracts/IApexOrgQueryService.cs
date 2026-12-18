using MagicOnion;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;

namespace Viv.Apex.Proxy.Contracts
{
    /// <summary>
    /// Apex 组织查询契约（MagicOnion：接口即 IDL）。
    /// 定时任务（Coser 的 OrgForeachBase）靠它分页遍历全部组织，不把 AtOrg 抄一份到别的服务。
    /// </summary>
    public interface IApexOrgQueryService : IService<IApexOrgQueryService>
    {
        /// <summary>分页取组织（未删除，按层级、Id 升序）。</summary>
        UnaryResult<GetOrgPageReply> GetOrgPageAsync(GetOrgPageRequest request);
    }
}
