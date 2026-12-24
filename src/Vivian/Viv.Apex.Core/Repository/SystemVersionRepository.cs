using Viv.Apex.Core.IRepository;
using Viv.Contracts.Abstractions;
using Viv.Delusion.Generic;
using Viv.Delusion.Magic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Apex.Core.Repository
{
    public class SystemVersionRepository : DataAccessBase, ISystemVersionRepository
    {
        public SystemVersionRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<PagedList<AtSystemVersion>> GetPagedListAsync(IApiPagedRequest request)
        {
            var (sql, parameter) = request.GetSqlQuery();
            return _dbContext.PageAsync<AtSystemVersion>(sql, request.PageIndex, request.PageSize, parameter);
        }

        public Task<AtSystemVersion?> GetAsync(long id)
            => _dbContext.SingleOrDefaultAsync<AtSystemVersion>(x => x.Id == id && !x.IsDeleted);

        public async Task<AtSystemVersion?> FindByCodeAsync(string code)
        {
            var rows = await _dbContext.FindListAsync<AtSystemVersion>(x => x.Code == code && !x.IsDeleted);
            return rows.FirstOrDefault();
        }

        public Task<bool> AddAsync(AtSystemVersion version)
            => _dbContext.InsertAsync(version);

        public Task<bool> UpdateAsync(AtSystemVersion version)
            => _dbContext.UpdateAsync(version);

        public Task<List<AtSystemVersionAppRelation>> ListRelationsAsync(IReadOnlyList<long> versionIds)
        {
            if (versionIds.Count == 0) return Task.FromResult(new List<AtSystemVersionAppRelation>());
            var ids = versionIds.ToList();
            return _dbContext.FindListAsync<AtSystemVersionAppRelation>(x => ids.Contains(x.SystemVersionId) && !x.IsDeleted);
        }

        public async Task ReplaceRelationsAsync(long versionId, IReadOnlyList<AtSystemVersionAppRelation> relations)
        {
            var wanted = relations.ToDictionary(x => x.ClientAppId);
            var existing = await _dbContext.FindListAsync<AtSystemVersionAppRelation>(
                x => x.SystemVersionId == versionId && !x.IsDeleted);

            foreach (var row in existing)
            {
                if (!wanted.TryGetValue(row.ClientAppId, out var next))
                {
                    await _dbContext.SoftDeleteAsync<AtSystemVersionAppRelation>(row.Id);
                    continue;
                }

                row.MenuMask = next.MenuMask;
                row.SubPageMask = next.SubPageMask;
                row.ButtonMask = next.ButtonMask;
                row.Status = next.Status;
                await _dbContext.UpdateAsync(row);
                wanted.Remove(row.ClientAppId);
            }

            foreach (var created in wanted.Values)
            {
                created.Id = IdMagic.NextId();
                created.SystemVersionId = versionId;
                await _dbContext.InsertAsync(created);
            }
        }
    }
}
