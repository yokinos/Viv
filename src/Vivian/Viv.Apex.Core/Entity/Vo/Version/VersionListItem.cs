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

        /// <summary>当前绑定的应用，以及已经折进掩码的菜单和动作。</summary>
        public List<VersionAppLink> Apps { get; set; } = [];

        /// <summary>当前绑定的客户端应用 Id。</summary>
        public List<long> ClientAppIds { get; set; } = [];

        public int AppCount { get; set; }
    }

    public class VersionAppLink
    {
        public long ClientAppId { get; set; }

        public List<long> MenuIds { get; set; } = [];

        public List<long> ActionIds { get; set; } = [];
    }
}
