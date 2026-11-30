using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.App
{
    public class SaveAppNoticeRequest : VivApiRequest
    {
        public long Id { get; set; }

        public long ClientAppId { get; set; }

        public EmNoticeBindType BindType { get; set; }

        /// <summary>全局固定 0。组织或租户填逗号分隔的 Id。</summary>
        [StringLength(2000)]
        public string? BindIds { get; set; }

        [Required]
        [StringLength(200)]
        [DisplayName("标题")]
        public string Title { get; set; } = string.Empty;

        public string? Content { get; set; }

        [StringLength(1000)]
        public string? CoverUrl { get; set; }

        public bool IsPopup { get; set; }

        public bool IsTop { get; set; }

        public DateTime StartTime { get; set; }

        public DateTime EndTime { get; set; }

        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (!Enum.IsDefined(BindType))
                return "可见范围不正确";
            if (string.IsNullOrWhiteSpace(Title))
                return "公告标题不能为空";
            if (EndTime <= StartTime)
                return "失效时间要晚于生效时间";
            if (CanonicalBindIds(BindType, BindIds) is null)
                return "绑定对象要填逗号分隔的 Id";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }

        /// <summary>全局固定为 0。组织或租户收成去重后的正整数 Id。</summary>
        public static string? CanonicalBindIds(EmNoticeBindType bindType, string? raw)
        {
            if (bindType == EmNoticeBindType.Global)
                return "0";

            var parts = (raw ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct()
                .ToList();
            if (parts.Count == 0 || parts.Any(part => !long.TryParse(part, out var id) || id <= 0))
                return null;
            return string.Join(',', parts);
        }
    }
}
