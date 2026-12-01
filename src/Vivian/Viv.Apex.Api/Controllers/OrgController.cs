using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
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

        /// <summary>
        /// 平台组织分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<OrgListItem>), StatusCodes.Status200OK)]
        [HttpPost("getOrgPage")]
        [VivRequirePermission(Permissions.Org.Menu)]
        public async Task<IActionResult> GetPageAsync(OrgPageRequest request)
        {
            return await _orgs.GetPageAsync(request);
        }

        /// <summary>
        /// 新增或更新组织：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveOrg")]
        [VivRequirePermission(Permissions.Org.Add, Permissions.Org.Edit)]
        public async Task<IActionResult> SaveAsync(SaveOrgRequest request)
        {
            return await _orgs.SaveAsync(request);
        }

        /// <summary>
        /// 删除组织
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteOrg")]
        [VivRequirePermission(Permissions.Org.Delete)]
        public async Task<IActionResult> DeleteAsync(ApiIdRequest request)
        {
            return await _orgs.DeleteAsync(request);
        }

        /// <summary>
        /// 组织当前的应用上限与点数
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(OrgCeilingOutput), StatusCodes.Status200OK)]
        [HttpPost("getOrgCeiling")]
        [VivRequirePermission(Permissions.Org.Ceiling)]
        public async Task<IActionResult> GetCeilingAsync(ApiIdRequest request)
        {
            return await _orgs.GetCeilingAsync(request);
        }

        /// <summary>
        /// 调整组织的应用上限与点数
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveOrgCeiling")]
        [VivRequirePermission(Permissions.Org.Ceiling)]
        public async Task<IActionResult> SaveCeilingAsync(SaveOrgCeilingRequest request)
        {
            return await _orgs.SaveCeilingAsync(request);
        }

        /// <summary>
        /// 组织已获授权的售卖范围
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(OrgSellRightsOutput), StatusCodes.Status200OK)]
        [HttpPost("getOrgSellRights")]
        [VivRequirePermission(Permissions.Org.SellRights)]
        public async Task<IActionResult> GetSellRightsAsync(ApiIdRequest request)
        {
            return await _orgs.GetSellRightsAsync(request);
        }

        /// <summary>
        /// 替换组织的售卖范围
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("saveOrgSellRights")]
        [VivRequirePermission(Permissions.Org.SellRights)]
        public async Task<IActionResult> SaveSellRightsAsync(SaveOrgSellRightsRequest request)
        {
            return await _orgs.SaveSellRightsAsync(request);
        }
    }
}
