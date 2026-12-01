using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
using Viv.Apex.Core.Entity.Dto.User;
using Viv.Apex.Core.Entity.Vo.User;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>
    /// 用户模块
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class UserController : ControllerBase
    {
        private readonly IUserService _userService;

        public UserController(IUserService userService)
        {
            _userService = userService;
        }

        /// <summary>
        /// 获取登录数据
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(GetLoginDataOutput), StatusCodes.Status200OK)]
        [HttpPost("getLoginData")]
        public async Task<IActionResult> GetLoginDataAsync(ApiEmptyRequest request)
        {
            // 刻意不标权限点：每个人都要读自己的登录态、菜单和按钮，标了就会把没员工管理权限的人挡在后台外
            return await _userService.GetLoginDataAsync(request);
        }

        /// <summary>平台员工分页。不含口令。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<StaffListItem>), StatusCodes.Status200OK)]
        [HttpPost("getStaffPage")]
        [VivRequirePermission(Permissions.User.Menu)]
        public async Task<IActionResult> GetStaffPageAsync(StaffPageRequest request)
        {
            return await _userService.GetStaffPageAsync(request);
        }

        /// <summary>新增或更新平台员工。Id 为 0 是新增，口令只在提交时更新。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveStaff")]
        [VivRequirePermission(Permissions.User.Add, Permissions.User.Edit)]
        public async Task<IActionResult> SaveStaffAsync(SaveStaffRequest request)
        {
            return await _userService.SaveStaffAsync(request);
        }

        /// <summary>一名员工当前挂着的角色。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(StaffRolesOutput), StatusCodes.Status200OK)]
        [HttpPost("getStaffRoles")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> GetStaffRolesAsync(ApiIdRequest request)
        {
            return await _userService.GetStaffRolesAsync(request);
        }

        /// <summary>替换一名员工的角色。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveStaffRoles")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> SaveStaffRolesAsync(SaveStaffRolesRequest request)
        {
            return await _userService.SaveStaffRolesAsync(request);
        }

        /// <summary>平台角色分页。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<RoleListItem>), StatusCodes.Status200OK)]
        [HttpPost("getRolePage")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> GetRolePageAsync(RolePageRequest request)
        {
            return await _userService.GetRolePageAsync(request);
        }

        /// <summary>新增或更新平台角色。Id 为 0 是新增。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveRole")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> SaveRoleAsync(SaveRoleRequest request)
        {
            return await _userService.SaveRoleAsync(request);
        }

        /// <summary>一个角色在各应用上已勾的菜单和动作。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(RoleGrantsOutput), StatusCodes.Status200OK)]
        [HttpPost("getRoleGrants")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> GetRoleGrantsAsync(ApiIdRequest request)
        {
            return await _userService.GetRoleGrantsAsync(request);
        }

        /// <summary>替换一个角色绑定的应用和权限位。不在列表里的应用会被拿掉。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveRoleGrants")]
        [VivRequirePermission(Permissions.User.Role)]
        public async Task<IActionResult> SaveRoleGrantsAsync(SaveRoleGrantsRequest request)
        {
            return await _userService.SaveRoleGrantsAsync(request);
        }
    }
}
