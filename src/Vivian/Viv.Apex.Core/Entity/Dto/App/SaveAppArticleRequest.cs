using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.App
{
    public class SaveAppArticleRequest : VivApiRequest
    {
        public long Id { get; set; }

        /// <summary>当前正在维护的应用。保存后的文章必须仍然挂着它。</summary>
        public long ClientAppId { get; set; }

        /// <summary>逗号分隔的应用 Id。可以挂多个应用。</summary>
        [Required]
        [StringLength(2000)]
        public string ClientAppIds { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        [DisplayName("标题")]
        public string Title { get; set; } = string.Empty;

        public string? Content { get; set; }

        [StringLength(500)]
        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (string.IsNullOrWhiteSpace(Title))
                return "文章标题不能为空";
            if (CanonicalAppIds(ClientAppIds, ClientAppId) is null)
                return "应用 Id 不正确，并且要包含当前应用";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }

        /// <summary>收成去重后的正整数 Id，并且必须包含当前应用。</summary>
        public static string? CanonicalAppIds(string? raw, long requiredAppId)
        {
            var parts = (raw ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct()
                .ToList();
            if (parts.Count == 0 || parts.Any(part => !long.TryParse(part, out var id) || id <= 0))
                return null;
            if (requiredAppId <= 0 || !parts.Contains(requiredAppId.ToString()))
                return null;
            return string.Join(',', parts);
        }
    }
}
