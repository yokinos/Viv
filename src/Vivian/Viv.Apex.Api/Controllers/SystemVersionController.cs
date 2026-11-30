using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Version;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>平台售卖版本。编码发出后不可改。已售客户权限是快照，这里改的是以后新售卖的模板。</summary>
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

        [ProducesResponseType(typeof(PagedList<VersionListItem>), StatusCodes.Status200OK)]
        [HttpPost("getVersionPage")]
        public async Task<IActionResult> GetPageAsync(VersionPageRequest request)
        {
            return await _versions.GetPageAsync(request);
        }

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveVersion")]
        public async Task<IActionResult> SaveAsync(SaveVersionRequest request)
        {
            return await _versions.SaveAsync(request);
        }

        [ProducesResponseType(typeof(VersionGrantsOutput), StatusCodes.Status200OK)]
        [HttpPost("getVersionGrants")]
        public async Task<IActionResult> GetGrantsAsync(ApiIdRequest request)
        {
            return await _versions.GetGrantsAsync(request);
        }

        [HttpPost("saveVersionGrants")]
        public async Task<IActionResult> SaveGrantsAsync(SaveVersionGrantsRequest request)
        {
            return await _versions.SaveGrantsAsync(request);
        }
    }
}
