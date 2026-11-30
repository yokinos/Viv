using Viv.Entity.Database.Herta;

namespace Viv.Herta.Core.IRepository
{
    public interface IGroupNoticeRepository
    {
        Task<EtGroupChatNotice?> GetAsync(long realmId, long groupId, long noticeId);

        Task<List<EtGroupChatNotice>> ListAsync(long realmId, long groupId);

        Task AddAsync(EtGroupChatNotice notice);

        Task RemoveAsync(long realmId, long groupId, long noticeId);
    }
}
