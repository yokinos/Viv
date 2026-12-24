using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Herta.Core.Repository
{
    public class ChatFriendApplyRepository : DataAccessBase, IChatFriendApplyRepository
    {
        private const int Pending = 0;

        public ChatFriendApplyRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<EtChatFriendApply?> GetAsync(long realmId, long applyId)
            => _dbContext.SingleOrDefaultAsync<EtChatFriendApply>(x => x.RealmId == realmId && x.Id == applyId);

        public Task<EtChatFriendApply?> GetPendingAsync(long realmId, long applyUserId, long targetUserId)
            => _dbContext.SingleOrDefaultAsync<EtChatFriendApply>(
                x => x.RealmId == realmId
                     && x.ApplyChatUserId == applyUserId
                     && x.TargetChatUserId == targetUserId
                     && x.Status == Pending);

        public Task<List<EtChatFriendApply>> ListIncomingPendingAsync(long realmId, long targetUserId)
            => _dbContext.FindListAsync<EtChatFriendApply>(
                x => x.RealmId == realmId && x.TargetChatUserId == targetUserId && x.Status == Pending);

        public async Task AddAsync(EtChatFriendApply apply)
        {
            if (!await _dbContext.InsertAsync(apply).ConfigureAwait(false))
                throw new InvalidOperationException("好友申请写入失败");
        }

        public Task UpdateAsync(EtChatFriendApply apply)
            => _dbContext.UpdateAsync(apply);
    }
}
