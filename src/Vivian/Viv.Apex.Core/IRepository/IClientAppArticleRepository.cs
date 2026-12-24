using Viv.Delusion.Generic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;

namespace Viv.Apex.Core.IRepository
{
    public interface IClientAppArticleRepository
    {
        Task<PagedList<AtClientAppArticle>> GetPagedListAsync(IApiPagedRequest request);

        Task<AtClientAppArticle?> GetAsync(long id);

        Task<bool> AddAsync(AtClientAppArticle article);

        Task<bool> UpdateAsync(AtClientAppArticle article);

        Task<bool> SoftDeleteAsync(long id);
    }
}
