using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.App
{
    public class SaveAppCarouselRequest : VivApiRequest
    {
        public long Id { get; set; }

        public long ClientAppId { get; set; }

        [Required]
        [StringLength(200)]
        [DisplayName("标题")]
        public string Title { get; set; } = string.Empty;

        [Required]
        [StringLength(1000)]
        [DisplayName("图片")]
        public string ImageUrl { get; set; } = string.Empty;

        /// <summary>同一应用内唯一，缓存按这个位置取。</summary>
        public byte Position { get; set; }

        public EmCarouselJumpType JumpType { get; set; }

        [StringLength(1000)]
        public string? JumpId { get; set; }

        public DateTime StartTime { get; set; }

        public DateTime EndTime { get; set; }

        public int Sort { get; set; }

        public EmStatus Status { get; set; }

        [StringLength(500)]
        public string? Remark { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (!Enum.IsDefined(JumpType))
                return "跳转类型不正确";
            if (string.IsNullOrWhiteSpace(Title))
                return "轮播标题不能为空";
            if (string.IsNullOrWhiteSpace(ImageUrl))
                return "轮播图片不能为空";
            if (EndTime <= StartTime)
                return "失效时间要晚于生效时间";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
