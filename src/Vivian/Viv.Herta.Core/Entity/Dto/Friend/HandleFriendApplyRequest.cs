using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Friend
{
    public class HandleFriendApplyRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "申请不合法")]
        [DisplayName("申请")]
        public long ApplyId { get; set; }

        [DisplayName("是否同意")]
        public bool Accept { get; set; }
    }
}
