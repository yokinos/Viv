using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core.Entity.Dto.Org;
using Viv.Apex.Core.Entity.Vo.Org;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>平台组织。编码发出后不可改。应用上限是售卖天花板，点数流水只记充值和调整。</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class OrgController : ControllerBase
    {
        private readonly IOrgService _orgs;

        public OrgController(IOrgService orgs)
        {
            _orgs = orgs;
        }

        [ProducesResponseType(typeof(PagedList<OrgListItem>), StatusCodes.Status200OK)]
        [HttpPost("getOrgPage")]
        public async Task<IActionResult> GetPageAsync(OrgPageRequest request)
        {
            return await _orgs.GetPageAsync(request);
        }

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveOrg")]
        public async Task<IActionResult> SaveAsync(SaveOrgRequest request)
        {
            return await _orgs.SaveAsync(request);
        }

        [HttpPost("deleteOrg")]
        public async Task<IActionResult> DeleteAsync(ApiIdRequest request)
        {
            return await _orgs.DeleteAsync(request);
        }

        [ProducesResponseType(typeof(OrgCeilingOutput), StatusCodes.Status200OK)]
        [HttpPost("getOrgCeiling")]
        public async Task<IActionResult> GetCeilingAsync(ApiIdRequest request)
        {
            return await _orgs.GetCeilingAsync(request);
        }

        [HttpPost("saveOrgCeiling")]
        public async Task<IActionResult> SaveCeilingAsync(SaveOrgCeilingRequest request)
        {
            return await _orgs.SaveCeilingAsync(request);
        }

        [ProducesResponseType(typeof(OrgSellRightsOutput), StatusCodes.Status200OK)]
        [HttpPost("getOrgSellRights")]
        public async Task<IActionResult> GetSellRightsAsync(ApiIdRequest request)
        {
            return await _orgs.GetSellRightsAsync(request);
        }

        [HttpPost("saveOrgSellRights")]
        public async Task<IActionResult> SaveSellRightsAsync(SaveOrgSellRightsRequest request)
        {
            return await _orgs.SaveSellRightsAsync(request);
        }
    }
}
