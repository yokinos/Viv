using Viv.Entity.Database.Herta;

namespace Viv.Herta.Core.IRepository
{
    public interface IChatFriendApplyRepository
    {
        Task<EtChatFriendApply?> GetAsync(long realmId, long applyId);

        Task<EtChatFriendApply?> GetPendingAsync(long realmId, long applyUserId, long targetUserId);

        Task<List<EtChatFriendApply>> ListIncomingPendingAsync(long realmId, long targetUserId);

        Task AddAsync(EtChatFriendApply apply);

        Task UpdateAsync(EtChatFriendApply apply);
    }
}
