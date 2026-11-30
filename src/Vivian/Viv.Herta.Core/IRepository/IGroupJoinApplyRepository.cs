using Viv.Entity.Database.Herta;

namespace Viv.Herta.Core.IRepository
{
    public interface IGroupJoinApplyRepository
    {
        Task<EtGroupJoinApply?> GetAsync(long realmId, long applyId);

        Task<EtGroupJoinApply?> GetPendingAsync(long realmId, long groupId, long applyUserId);

        Task<List<EtGroupJoinApply>> ListPendingAsync(long realmId, long groupId);

        Task AddAsync(EtGroupJoinApply apply);

        Task UpdateAsync(EtGroupJoinApply apply);
    }
}
