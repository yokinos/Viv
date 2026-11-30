using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.User
{
    /// <summary>替换一名员工的角色。空列表表示不挂任何角色。</summary>
    public class SaveStaffRolesRequest : VivApiRequest
    {
        /// <summary>员工 Id。</summary>
        public long UserId { get; set; }

        /// <summary>角色 Id 列表。</summary>
        public List<long> RoleIds { get; set; } = [];

        public override string Validate()
        {
            if (UserId <= 0)
                return "请指定员工";
            if (RoleIds is null || RoleIds.Any(id => id <= 0))
                return "角色不正确";
            return base.Validate();
        }
    }
}
