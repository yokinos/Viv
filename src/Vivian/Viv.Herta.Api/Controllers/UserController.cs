using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Viv.Herta.Core.Entity.Dto.User;
using Viv.Herta.Core.Entity.Vo.User;
using Viv.Herta.Core.IService;

namespace Viv.Herta.Api.Controllers
{
    /// <summary>聊天账号资料</summary>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class UserController : ControllerBase
    {
        private readonly IUserService _userService;

        public UserController(IUserService userService)
        {
            _userService = userService;
        }

        /// <summary>当前登录账号</summary>
        [HttpGet("me")]
        [ProducesResponseType(typeof(ChatUserMeOutput), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetMeAsync()
        {
            return await _userService.GetMeAsync();
        }

        /// <summary>按用户 Id 批量取展示资料。会话列表的单聊不带名字，客户端用 TargetId 来查。</summary>
        [HttpPost("profiles")]
        [ProducesResponseType(typeof(List<ChatUserProfileOutput>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetProfilesAsync(GetProfilesRequest request)
        {
            return await _userService.GetProfilesAsync(request);
        }

        /// <summary>改自己的昵称、签名、头像</summary>
        [HttpPost("profile")]
        public async Task<IActionResult> UpdateProfileAsync(UpdateProfileRequest request)
        {
            return await _userService.UpdateProfileAsync(request);
        }
    }
}
