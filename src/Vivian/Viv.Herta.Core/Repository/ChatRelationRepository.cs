using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Herta.Core.Repository
{
    public class ChatRelationRepository : DataAccessBase, IChatRelationRepository
    {
        private const int FriendStatus = 1;

        public ChatRelationRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<EtChatUserRelation?> GetAsync(long realmId, long selfUserId, long targetUserId)
            => _dbContext.SingleOrDefaultAsync<EtChatUserRelation>(
                x => x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId);

        public Task<List<EtChatUserRelation>> ListFriendsAsync(long realmId, long selfUserId)
            => _dbContext.FindListAsync<EtChatUserRelation>(
                x => x.RealmId == realmId
                     && x.SelfChatUserId == selfUserId
                     && x.RelationStatus == FriendStatus
                     && x.BlackAt == null);

        public async Task AddAsync(EtChatUserRelation relation)
        {
            if (!await _dbContext.InsertAsync(relation).ConfigureAwait(false))
                throw new InvalidOperationException("好友关系写入失败");
        }

        public Task UpdateAsync(EtChatUserRelation relation)
            => _dbContext.UpdateAsync(relation);

        public async Task RemovePairAsync(long realmId, long userId, long otherUserId)
        {
            await _dbContext.SoftDeleteAsync<EtChatUserRelation>(
                x => x.RealmId == realmId && x.SelfChatUserId == userId && x.TargetChatUserId == otherUserId)
                .ConfigureAwait(false);

            await _dbContext.SoftDeleteAsync<EtChatUserRelation>(
                x => x.RealmId == realmId && x.SelfChatUserId == otherUserId && x.TargetChatUserId == userId)
                .ConfigureAwait(false);
        }
    }
}
