using Viv.Delusion.Generic;
using Viv.Elysia.Interface;
using Viv.Entity.Database.Apex;

namespace Viv.Apex.Core.IRepository
{
    /// <summary>平台售卖版本。权限掩码在关联表，不在主表。</summary>
    public interface ISystemVersionRepository
    {
        Task<PagedList<AtSystemVersion>> GetPagedListAsync(IApiPagedRequest request);

        Task<AtSystemVersion?> GetAsync(long id);

        Task<AtSystemVersion?> FindByCodeAsync(string code);

        Task<bool> AddAsync(AtSystemVersion version);

        Task<bool> UpdateAsync(AtSystemVersion version);

        Task<List<AtSystemVersionAppRelation>> ListRelationsAsync(IReadOnlyList<long> versionIds);

        /// <summary>按应用整组替换。不在列表里的关联软删，已有行只改掩码。</summary>
        Task ReplaceRelationsAsync(long versionId, IReadOnlyList<AtSystemVersionAppRelation> relations);
    }
}
