using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Herta.Core.Repository
{
    public class ChatBlackRepository : DataAccessBase, IChatBlackRepository
    {
        public ChatBlackRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public async Task<bool> IsBlockedAsync(long realmId, long userId, long otherUserId)
        {
            if (await GetAsync(realmId, userId, otherUserId).ConfigureAwait(false) != null)
                return true;

            return await GetAsync(realmId, otherUserId, userId).ConfigureAwait(false) != null;
        }

        public Task<EtChatBlack?> GetAsync(long realmId, long selfUserId, long targetUserId)
            => _dbContext.SingleOrDefaultAsync<EtChatBlack>(
                x => x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId);

        public Task<List<EtChatBlack>> ListAsync(long realmId, long selfUserId)
            => _dbContext.FindListAsync<EtChatBlack>(x => x.RealmId == realmId && x.SelfChatUserId == selfUserId);

        public async Task AddAsync(EtChatBlack row)
        {
            if (!await _dbContext.InsertAsync(row).ConfigureAwait(false))
                throw new InvalidOperationException("黑名单写入失败");
        }

        public Task RemoveAsync(long realmId, long selfUserId, long targetUserId)
            => _dbContext.SoftDeleteAsync<EtChatBlack>(
                x => x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId);
    }
}
