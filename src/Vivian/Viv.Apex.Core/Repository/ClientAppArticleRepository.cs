using Viv.Apex.Core.IRepository;
using Viv.Contracts.Abstractions;
using Viv.Delusion.Generic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Apex.Core.Repository
{
    public class ClientAppArticleRepository : DataAccessBase, IClientAppArticleRepository
    {
        public ClientAppArticleRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<PagedList<AtClientAppArticle>> GetPagedListAsync(IApiPagedRequest request)
        {
            var (sql, parameter) = request.GetSqlQuery();
            return _dbContext.PageAsync<AtClientAppArticle>(sql, request.PageIndex, request.PageSize, parameter);
        }

        public Task<AtClientAppArticle?> GetAsync(long id)
            => _dbContext.SingleOrDefaultAsync<AtClientAppArticle>(x => x.Id == id && !x.IsDeleted);

        public Task<bool> AddAsync(AtClientAppArticle article)
            => _dbContext.InsertAsync(article);

        public Task<bool> UpdateAsync(AtClientAppArticle article)
            => _dbContext.UpdateAsync(article);

        public Task<bool> SoftDeleteAsync(long id)
            => _dbContext.SoftDeleteAsync<AtClientAppArticle>(id);
    }
}
