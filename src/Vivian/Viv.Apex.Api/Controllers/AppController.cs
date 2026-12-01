using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Vo.App;
using Viv.Apex.Core.Entity.Vo.Menu;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>
    /// 客户端应用后台模块：应用分页/维护，以及某个应用下的菜单、子页面与动作
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class AppController : ControllerBase
    {
        private readonly IClientAppService _clientAppService;
        private readonly IMenuService _menuService;

        public AppController(IClientAppService clientAppService, IMenuService menuService)
        {
            _clientAppService = clientAppService;
            _menuService = menuService;
        }

        /// <summary>
        /// 应用分页。关键字匹配名称或 AppKey，响应不含密钥
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<ClientAppListItem>), StatusCodes.Status200OK)]
        [HttpPost("getAppPage")]
        [VivRequirePermission(Permissions.App.Menu)]
        public async Task<IActionResult> GetAppPageAsync(AppPageRequest request)
        {
            return await _clientAppService.GetPageAsync(request);
        }

        /// <summary>
        /// 新增或更新应用：Id 为 0 是新增，密钥只在新增时返回一次
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(SaveAppOutput), StatusCodes.Status200OK)]
        [HttpPost("saveApp")]
        [VivRequirePermission(Permissions.App.Add, Permissions.App.Edit)]
        public async Task<IActionResult> SaveAppAsync(SaveAppRequest request)
        {
            return await _clientAppService.SaveAsync(request);
        }

        /// <summary>
        /// 按 Id 取单个应用（不含密钥）
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(ClientAppListItem), StatusCodes.Status200OK)]
        [HttpPost("getApp")]
        [VivRequirePermission(Permissions.App.Menu)]
        public async Task<IActionResult> GetAppAsync(ApiIdRequest request)
        {
            return await _clientAppService.GetAppAsync(request);
        }

        /// <summary>
        /// 指定应用的上级菜单候选项（只带 Id/上级/名称/排序/类型）
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(List<MenuOption>), StatusCodes.Status200OK)]
        [HttpPost("getMenuOptions")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> GetMenuOptionsAsync(ApiIdRequest request)
        {
            return await _menuService.GetMenuOptionsAsync(request);
        }

        /// <summary>
        /// 指定应用的权限树。目录和页面用菜单 Id，动作用动作 Id
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(List<NodeItem>), StatusCodes.Status200OK)]
        [HttpPost("getAppPermissions")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> GetAppPermissionsAsync(ApiIdRequest request)
        {
            return await _menuService.GetPermissionTreeAsync(request);
        }

        /// <summary>
        /// 指定应用的菜单分页，行上带子页面与动作
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppMenuRow>), StatusCodes.Status200OK)]
        [HttpPost("getMenuPage")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> GetMenuPageAsync(AppMenuPageRequest request)
        {
            return await _menuService.GetAdminPageAsync(request);
        }

        /// <summary>
        /// 给指定应用新增或更新菜单：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveMenu")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> SaveMenuAsync(SaveAppMenuRequest request)
        {
            return await _menuService.SaveForAppAsync(request);
        }

        /// <summary>
        /// 删除指定应用下的菜单：软删菜单本身、子页面与动作；有子菜单时拒绝
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteMenu")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> DeleteMenuAsync(DeleteAppMenuRequest request)
        {
            return await _menuService.DeleteForAppAsync(request);
        }

        /// <summary>
        /// 给指定应用下的页面菜单新增或更新动作（权限点）：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveMenuAction")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> SaveMenuActionAsync(SaveAppMenuActionRequest request)
        {
            return await _menuService.SaveActionForAppAsync(request);
        }

        /// <summary>
        /// 删除指定应用下的菜单动作（权限点）
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteMenuAction")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> DeleteMenuActionAsync(DeleteAppMenuActionRequest request)
        {
            return await _menuService.DeleteActionForAppAsync(request);
        }

        /// <summary>
        /// 给指定应用下的页面菜单新增或更新子页面：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveMenuSubPage")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> SaveMenuSubPageAsync(SaveAppMenuSubPageRequest request)
        {
            return await _menuService.SaveSubPageForAppAsync(request);
        }

        /// <summary>
        /// 删除指定应用下的子页面
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteMenuSubPage")]
        [VivRequirePermission(Permissions.App.MenuManage)]
        public async Task<IActionResult> DeleteMenuSubPageAsync(DeleteAppMenuSubPageRequest request)
        {
            return await _menuService.DeleteSubPageForAppAsync(request);
        }

        /// <summary>某个应用的安装包版本分页。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppVersionListItem>), StatusCodes.Status200OK)]
        [HttpPost("getVersionPage")]
        [VivRequirePermission(Permissions.App.Version)]
        public async Task<IActionResult> GetVersionPageAsync(AppVersionPageRequest request)
        {
            return await _clientAppService.GetVersionPageAsync(request);
        }

        /// <summary>新增或更新安装包版本。Id 为 0 是新增。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveVersion")]
        [VivRequirePermission(Permissions.App.Version)]
        public async Task<IActionResult> SaveVersionAsync(SaveAppVersionRequest request)
        {
            return await _clientAppService.SaveVersionAsync(request);
        }

        /// <summary>软删安装包版本。全量上线的要先下线。</summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteVersion")]
        [VivRequirePermission(Permissions.App.Version)]
        public async Task<IActionResult> DeleteVersionAsync(DeleteAppVersionRequest request)
        {
            return await _clientAppService.DeleteVersionAsync(request);
        }
    }
}
