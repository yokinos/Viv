using Viv.Apex.Core.Entity.Dto.User;
using Viv.Elysia.Request;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    public interface IUserService
    {
        Task<VivApiResult> GetLoginDataAsync(ApiEmptyRequest request);

        /// <summary>平台员工分页。</summary>
        Task<VivApiResult> GetStaffPageAsync(StaffPageRequest request);

        /// <summary>新增或更新平台员工。</summary>
        Task<VivApiResult> SaveStaffAsync(SaveStaffRequest request);

        /// <summary>一名员工当前的角色 Id。</summary>
        Task<VivApiResult> GetStaffRolesAsync(ApiIdRequest request);

        /// <summary>替换一名员工的角色。</summary>
        Task<VivApiResult> SaveStaffRolesAsync(SaveStaffRolesRequest request);

        /// <summary>平台角色分页。</summary>
        Task<VivApiResult> GetRolePageAsync(RolePageRequest request);

        /// <summary>新增或更新平台角色。</summary>
        Task<VivApiResult> SaveRoleAsync(SaveRoleRequest request);

        /// <summary>一个角色在各应用上已勾的菜单和动作。</summary>
        Task<VivApiResult> GetRoleGrantsAsync(ApiIdRequest request);

        /// <summary>替换一个角色绑定的应用和权限位。</summary>
        Task<VivApiResult> SaveRoleGrantsAsync(SaveRoleGrantsRequest request);
    }
}
