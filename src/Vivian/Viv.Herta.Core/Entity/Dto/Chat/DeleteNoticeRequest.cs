using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Chat
{
    public class DeleteNoticeRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "群不合法")]
        [DisplayName("群")]
        public long GroupId { get; set; }

        [Range(1, long.MaxValue, ErrorMessage = "公告不合法")]
        [DisplayName("公告")]
        public long NoticeId { get; set; }
    }
}
