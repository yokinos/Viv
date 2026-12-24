using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Herta.Core.Repository
{
    public class GroupJoinApplyRepository : DataAccessBase, IGroupJoinApplyRepository
    {
        private const int Pending = 0;

        public GroupJoinApplyRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<EtGroupJoinApply?> GetAsync(long realmId, long applyId)
            => _dbContext.SingleOrDefaultAsync<EtGroupJoinApply>(x => x.RealmId == realmId && x.Id == applyId);

        public Task<EtGroupJoinApply?> GetPendingAsync(long realmId, long groupId, long applyUserId)
            => _dbContext.SingleOrDefaultAsync<EtGroupJoinApply>(
                x => x.RealmId == realmId
                     && x.GroupChatId == groupId
                     && x.ApplyChatUserId == applyUserId
                     && x.Status == Pending);

        public Task<List<EtGroupJoinApply>> ListPendingAsync(long realmId, long groupId)
            => _dbContext.FindListAsync<EtGroupJoinApply>(
                x => x.RealmId == realmId && x.GroupChatId == groupId && x.Status == Pending);

        public async Task AddAsync(EtGroupJoinApply apply)
        {
            if (!await _dbContext.InsertAsync(apply).ConfigureAwait(false))
                throw new InvalidOperationException("入群申请写入失败");
        }

        public Task UpdateAsync(EtGroupJoinApply apply)
            => _dbContext.UpdateAsync(apply);
    }
}
