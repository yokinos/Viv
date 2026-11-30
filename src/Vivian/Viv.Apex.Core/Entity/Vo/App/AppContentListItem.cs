using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.App
{
    public class AppSettingListItem
    {
        public long Id { get; set; }
        public long ClientAppId { get; set; }
        public long GroupId { get; set; }
        public string ConfigKey { get; set; } = string.Empty;
        public string? ConfigValue { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Remark { get; set; }
        public EmStatus Status { get; set; }
    }

    public class AppNoticeListItem
    {
        public long Id { get; set; }
        public long ClientAppId { get; set; }
        public EmNoticeBindType BindType { get; set; }
        public string BindIds { get; set; } = "0";
        public string Title { get; set; } = string.Empty;
        public string? Content { get; set; }
        public string? CoverUrl { get; set; }
        public bool IsPopup { get; set; }
        public bool IsTop { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public EmStatus Status { get; set; }
    }

    public class AppCarouselListItem
    {
        public long Id { get; set; }
        public long ClientAppId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public byte Position { get; set; }
        public EmCarouselJumpType JumpType { get; set; }
        public string? JumpId { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int Sort { get; set; }
        public EmStatus Status { get; set; }
        public string? Remark { get; set; }
    }

    public class AppArticleListItem
    {
        public long Id { get; set; }
        public string ClientAppIds { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Content { get; set; }
        public string? Remark { get; set; }
        public EmStatus Status { get; set; }
    }
}
