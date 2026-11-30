using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Viv.Herta.Core.Entity.Dto.Friend;
using Viv.Herta.Core.Entity.Vo.Friend;
using Viv.Herta.Core.IService;

namespace Viv.Herta.Api.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class FriendController : ControllerBase
    {
        private readonly IFriendService _friends;

        public FriendController(IFriendService friends)
        {
            _friends = friends;
        }

        /// <summary>申请加好友</summary>
        [HttpPost("apply")]
        public async Task<IActionResult> ApplyAsync(FriendApplyRequest request)
        {
            return await _friends.ApplyAsync(request);
        }

        /// <summary>别人发给我的待处理申请</summary>
        [HttpGet("applies")]
        [ProducesResponseType(typeof(List<FriendApplyItemOutput>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ListIncomingAppliesAsync()
        {
            return await _friends.ListIncomingAppliesAsync();
        }

        /// <summary>同意或拒绝好友申请</summary>
        [HttpPost("applies/handle")]
        public async Task<IActionResult> HandleApplyAsync(HandleFriendApplyRequest request)
        {
            return await _friends.HandleApplyAsync(request);
        }

        /// <summary>好友列表</summary>
        [HttpGet]
        [ProducesResponseType(typeof(List<FriendItemOutput>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ListFriendsAsync()
        {
            return await _friends.ListFriendsAsync();
        }

        /// <summary>删除好友，两个方向一起删</summary>
        [HttpPost("remove")]
        public async Task<IActionResult> RemoveFriendAsync(FriendUserRequest request)
        {
            return await _friends.RemoveFriendAsync(request);
        }

        /// <summary>拉黑。之后双方的单聊都发不出去</summary>
        [HttpPost("black")]
        public async Task<IActionResult> AddBlackAsync(FriendUserRequest request)
        {
            return await _friends.AddBlackAsync(request);
        }

        /// <summary>取消拉黑</summary>
        [HttpPost("black/remove")]
        public async Task<IActionResult> RemoveBlackAsync(FriendUserRequest request)
        {
            return await _friends.RemoveBlackAsync(request);
        }

        /// <summary>黑名单</summary>
        [HttpGet("black")]
        [ProducesResponseType(typeof(List<FriendItemOutput>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ListBlackAsync()
        {
            return await _friends.ListBlackAsync();
        }
    }
}
