using Viv.Engine.Abstractions;
using Viv.Herta.Core.Entity.Dto.Friend;

namespace Viv.Herta.Core.IService
{
    public interface IFriendService
    {
        Task<VivApiResult> ApplyAsync(FriendApplyRequest request);

        Task<VivApiResult> ListIncomingAppliesAsync();

        Task<VivApiResult> HandleApplyAsync(HandleFriendApplyRequest request);

        Task<VivApiResult> ListFriendsAsync();

        Task<VivApiResult> RemoveFriendAsync(FriendUserRequest request);

        Task<VivApiResult> AddBlackAsync(FriendUserRequest request);

        Task<VivApiResult> RemoveBlackAsync(FriendUserRequest request);

        Task<VivApiResult> ListBlackAsync();
    }
}
