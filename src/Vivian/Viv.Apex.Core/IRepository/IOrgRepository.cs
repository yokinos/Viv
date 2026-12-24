using Viv.Delusion.Generic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;

namespace Viv.Apex.Core.IRepository
{
    /// <summary>
    /// 组织仓储接口
    /// 缓存 Key: OrgId，一次缓存 Org + 它的 AppRelation 列表
    /// </summary>
    public interface IOrgRepository
    {
        /// <summary>
        /// 新增组织
        /// </summary>
        Task<bool> AddOrgAsync(AtOrg org);

        /// <summary>
        /// 更新组织
        /// </summary>
        Task<bool> UpdateOrgAsync(AtOrg org);

        /// <summary>
        /// 物理删除组织
        /// </summary>
        Task<bool> DeleteOrgAsync(long orgId);

        /// <summary>
        /// 软删除组织
        /// </summary>
        Task<bool> SoftDeleteOrgAsync(long orgId);

        /// <summary>
        /// 根据Id获取组织及其App权限列表（缓存优先）
        /// </summary>
        Task<(AtOrg? Org, List<AtOrgAppRelation>? Relations)> GetOrgAsync(long orgId);

        /// <summary>
        /// 根据编码获取组织及其App权限列表（缓存优先）
        /// </summary>
        Task<(AtOrg? Org, List<AtOrgAppRelation>? Relations)> GetOrgByOrgCodeAsync(string orgCode);

        /// <summary>
        /// 获取子组织列表
        /// </summary>
        Task<List<AtOrg>> GetOrgChildrenAsync(long parentId);

        /// <summary>
        /// 分页查询组织
        /// </summary>
        Task<PagedList<AtOrg>> GetOrgPagedListAsync(IApiPagedRequest request);

        /// <summary>
        /// 新增组织应用关联
        /// </summary>
        Task<bool> AddRelationAsync(AtOrgAppRelation relation);

        /// <summary>
        /// 更新组织应用关联
        /// </summary>
        Task<bool> UpdateRelationAsync(AtOrgAppRelation relation);

        /// <summary>
        /// 物理删除组织应用关联（按 OrgId + ClientAppId）
        /// </summary>
        Task<bool> DeleteRelationAsync(long orgId, long clientAppId);

        /// <summary>
        /// 软删除组织应用关联（按 OrgId + ClientAppId）
        /// </summary>
        Task<bool> SoftDeleteRelationAsync(long orgId, long clientAppId);

        /// <summary>
        /// 获取指定组织的所有应用关联
        /// </summary>
        Task<List<AtOrgAppRelation>> GetRelationsByOrgAsync(long orgId);

        /// <summary>
        /// 分页查询组织应用关联
        /// </summary>
        Task<PagedList<AtOrgAppRelation>> GetPagedRelationListAsync(IApiPagedRequest request);

        /// <summary>全部未删除组织，用来算层级和上级。</summary>
        Task<List<AtOrg>> ListOrgsAsync();

        /// <summary>某个组织当前能卖的版本。</summary>
        Task<List<AtOrgSystemVersion>> ListSellRightsAsync(long orgId);

        Task<bool> AddSellRightAsync(AtOrgSystemVersion right);

        Task<bool> UpdateSellRightAsync(AtOrgSystemVersion right);

        Task<bool> SoftDeleteSellRightAsync(long id);

        Task AddPointLogAsync(AtOrgSystemVersionPointLog log);
    }
}
