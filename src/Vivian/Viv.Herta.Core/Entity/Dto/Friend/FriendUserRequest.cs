using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Friend
{
    public class FriendUserRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "用户不合法")]
        [DisplayName("用户")]
        public long UserId { get; set; }
    }
}
