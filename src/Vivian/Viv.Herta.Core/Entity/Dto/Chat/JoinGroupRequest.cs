using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Chat
{
    public class JoinGroupRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "群不合法")]
        [DisplayName("群")]
        public long GroupId { get; set; }

        [StringLength(200)]
        [DisplayName("验证留言")]
        public string? Remark { get; set; }
    }
}
