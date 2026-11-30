using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Chat
{
    public class HandleJoinApplyRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "群不合法")]
        [DisplayName("群")]
        public long GroupId { get; set; }

        [Range(1, long.MaxValue, ErrorMessage = "申请不合法")]
        [DisplayName("申请")]
        public long ApplyId { get; set; }

        [DisplayName("是否同意")]
        public bool Accept { get; set; }
    }
}
