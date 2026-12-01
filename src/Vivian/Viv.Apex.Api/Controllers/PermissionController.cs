using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
using Viv.Apex.Core.IService;
using Viv.Elysia.Attributes;
using Viv.Elysia.Permission;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>
    /// 权限编码目录：代码里声明了哪些编码。给后台配权限点时下拉选择用，
    /// 免得把 <c>app:add</c> 手打错 —— 拼错不报错，只会在运行期表现成没权限。
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class PermissionController : ControllerBase
    {
        private readonly IPermissionService _permissions;

        public PermissionController(IPermissionService permissions)
        {
            _permissions = permissions;
        }

        /// <summary>
        /// 权限编码树。分组来自 <see cref="Permissions"/> 的嵌套类，叶子是常量，<c>Kind</c> 区分模块与动作。
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(List<PermissionCatalogNode>), StatusCodes.Status200OK)]
        [HttpPost("getCatalog")]
        public async Task<IActionResult> GetCatalogAsync(ApiEmptyRequest request)
        {
            // 刻意不标权限点：这是代码常量的目录，不含任何业务数据。
            // 标了反而会让「只能看员工管理」的人配不了自己那块菜单的编码。
            return await _permissions.GetCatalogAsync(request);
        }
    }
}
