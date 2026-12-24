using Viv.Engine.Abstractions;
using Viv.Herta.Core.Entity.Dto.User;

namespace Viv.Herta.Core.IService
{
    /// <summary>聊天账号资料。会话列表的单聊不带名字和头像，客户端按用户 Id 来这里取。</summary>
    public interface IUserService
    {
        Task<VivApiResult> GetMeAsync();

        Task<VivApiResult> GetProfilesAsync(GetProfilesRequest request);

        Task<VivApiResult> UpdateProfileAsync(UpdateProfileRequest request);
    }
}
