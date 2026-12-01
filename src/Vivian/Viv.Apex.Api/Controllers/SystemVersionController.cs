using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Version;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>平台售卖版本。编码发出后不可改。绑定的应用改完立即对已购买的客户生效。</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class SystemVersionController : ControllerBase
    {
        private readonly ISystemVersionService _versions;

        public SystemVersionController(ISystemVersionService versions)
        {
            _versions = versions;
        }

        /// <summary>
        /// 平台售卖版本分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<VersionListItem>), StatusCodes.Status200OK)]
        [HttpPost("getVersionPage")]
        [VivRequirePermission(Permissions.Version.Menu)]
        public async Task<IActionResult> GetPageAsync(VersionPageRequest request)
        {
            return await _versions.GetPageAsync(request);
        }

        /// <summary>
        /// 新增或更新版本：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveVersion")]
        [VivRequirePermission(Permissions.Version.Add, Permissions.Version.Edit)]
        public async Task<IActionResult> SaveAsync(SaveVersionRequest request)
        {
            return await _versions.SaveAsync(request);
        }
    }
}
