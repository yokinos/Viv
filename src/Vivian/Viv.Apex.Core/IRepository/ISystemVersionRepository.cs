using Viv.Delusion.Generic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;

namespace Viv.Apex.Core.IRepository
{
    /// <summary>平台售卖版本，以及它当前绑定的应用。</summary>
    public interface ISystemVersionRepository
    {
        Task<PagedList<AtSystemVersion>> GetPagedListAsync(IApiPagedRequest request);

        Task<AtSystemVersion?> GetAsync(long id);

        Task<AtSystemVersion?> FindByCodeAsync(string code);

        Task<bool> AddAsync(AtSystemVersion version);

        Task<bool> UpdateAsync(AtSystemVersion version);

        Task<List<AtSystemVersionAppRelation>> ListRelationsAsync(IReadOnlyList<long> versionIds);

        /// <summary>按应用整组替换。不在列表里的关联软删。</summary>
        Task ReplaceRelationsAsync(long versionId, IReadOnlyList<AtSystemVersionAppRelation> relations);
    }
}
