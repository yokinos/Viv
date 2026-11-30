using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Chat
{
    public class PublishNoticeRequest : VivApiRequest
    {
        [Range(1, long.MaxValue, ErrorMessage = "群不合法")]
        [DisplayName("群")]
        public long GroupId { get; set; }

        [Required]
        [StringLength(200)]
        [DisplayName("标题")]
        public string? Title { get; set; }

        [Required]
        [DisplayName("内容")]
        public string? Content { get; set; }

        [DisplayName("置顶")]
        public bool IsTop { get; set; }
    }
}
