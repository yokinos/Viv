using Viv.Entity.Database.Herta;

namespace Viv.Herta.Core.IRepository
{
    public interface IChatBlackRepository
    {
        /// <summary>任一方向有黑名单行即为拉黑。单聊发送用它挡消息。</summary>
        Task<bool> IsBlockedAsync(long realmId, long userId, long otherUserId);

        Task<EtChatBlack?> GetAsync(long realmId, long selfUserId, long targetUserId);

        Task<List<EtChatBlack>> ListAsync(long realmId, long selfUserId);

        Task AddAsync(EtChatBlack row);

        Task RemoveAsync(long realmId, long selfUserId, long targetUserId);
    }
}
