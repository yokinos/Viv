using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.Version
{
    /// <summary>版本列表行。价格单位是分。</summary>
    public class VersionListItem
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public long Price { get; set; }

        public int ValidDays { get; set; }

        public string? Description { get; set; }

        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public int AppCount { get; set; }
    }
}
