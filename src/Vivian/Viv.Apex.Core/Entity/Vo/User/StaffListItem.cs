using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.User
{
    /// <summary>员工列表行。不含口令。</summary>
    public class StaffListItem
    {
        /// <summary>用户 Id。</summary>
        public long Id { get; set; }

        /// <summary>登录名。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>昵称。</summary>
        public string? NickName { get; set; }

        /// <summary>手机号。</summary>
        public string? Phone { get; set; }

        /// <summary>是否超级管理员。</summary>
        public bool IsSuperAdmin { get; set; }

        /// <summary>启用或停用。</summary>
        public EmStatus Status { get; set; }

        /// <summary>已挂角色名称。</summary>
        public List<string> RoleNames { get; set; } = [];
    }
}
