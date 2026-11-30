namespace Viv.Apex.Core.Entity.Vo.User
{
    /// <summary>一名员工当前挂着的角色。</summary>
    public class StaffRolesOutput
    {
        /// <summary>角色 Id。</summary>
        public List<long> RoleIds { get; set; } = [];
    }
}
