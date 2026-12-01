using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.User
{
    /// <summary>角色列表行。</summary>
    public class RoleListItem
    {
        /// <summary>角色 Id。</summary>
        public long Id { get; set; }

        /// <summary>角色名称。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>角色编码。</summary>
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>备注。</summary>
        public string? Remark { get; set; }

        /// <summary>启用或停用。</summary>
        public EmStatus Status { get; set; }

        /// <summary>已分配的应用数。一行授权（哪怕掩码是 0）算一个。</summary>
        public int AppCount { get; set; }
    }
}
