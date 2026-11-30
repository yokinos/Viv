using Viv.Entity.Database.Herta;

namespace Viv.Herta.Core.IRepository
{
    /// <summary>好友关系。一行是「我看对方」的方向，互为好友是两行。</summary>
    public interface IChatRelationRepository
    {
        Task<EtChatUserRelation?> GetAsync(long realmId, long selfUserId, long targetUserId);

        /// <summary>我这边状态已是好友、且没有拉黑时间的关系。</summary>
        Task<List<EtChatUserRelation>> ListFriendsAsync(long realmId, long selfUserId);

        Task AddAsync(EtChatUserRelation relation);

        Task UpdateAsync(EtChatUserRelation relation);

        /// <summary>两个方向一起软删。没有行也算成功。</summary>
        Task RemovePairAsync(long realmId, long userId, long otherUserId);
    }
}
