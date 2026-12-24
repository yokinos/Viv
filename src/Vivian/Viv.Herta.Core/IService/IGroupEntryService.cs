using Viv.Engine.Abstractions;
using Viv.Herta.Core.Entity.Dto.Chat;

namespace Viv.Herta.Core.IService
{
    /// <summary>群公告和入群申请。成员变更仍走和拉人进群同一条事件。</summary>
    public interface IGroupEntryService
    {
        Task<VivApiResult> ListNoticesAsync(long groupId);

        Task<VivApiResult> PublishNoticeAsync(PublishNoticeRequest request);

        Task<VivApiResult> DeleteNoticeAsync(DeleteNoticeRequest request);

        Task<VivApiResult> ApplyJoinAsync(JoinGroupRequest request);

        Task<VivApiResult> ListJoinAppliesAsync(long groupId);

        Task<VivApiResult> HandleJoinApplyAsync(HandleJoinApplyRequest request);
    }
}
