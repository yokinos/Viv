using MagicOnion;
using MagicOnion.Server;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Proxy.Contracts;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Entity.Enums;
using CoreOrgPageRequest = Viv.Apex.Core.Entity.Dto.Org.OrgPageRequest;

namespace Viv.Apex.Api.Rpc
{
    /// <summary>
    /// 组织分页查询（MagicOnion 服务）。定时任务（Coser 的 OrgForeachBase）靠它遍历全部组织，
    /// 不把 AtOrg 抄一份到别的服务。验签与上下文水合在框架的 <c>VivIdentityFilter</c> 里完成。
    /// </summary>
    public sealed class ApexOrgQueryService : ServiceBase<IApexOrgQueryService>, IApexOrgQueryService
    {
        private readonly IOrgRepository _orgs;

        public ApexOrgQueryService(IOrgRepository orgs)
        {
            _orgs = orgs;
        }

        public async UnaryResult<GetOrgPageReply> GetOrgPageAsync(GetOrgPageRequest request)
        {
            // 分页参数在服务端再收敛一次（调用方也可能不收敛）
            var index = Math.Max(1, request.PageIndex);
            var size = Math.Clamp(request.PageSize, 1, 200);

            var page = await _orgs.GetOrgPagedListAsync(new CoreOrgPageRequest
            {
                PageIndex = index,
                PageSize = size
            }).ConfigureAwait(false);

            var reply = new GetOrgPageReply
            {
                TotalCount = (int)page.TotalCount,
                TotalPages = page.TotalPages
            };

            foreach (var org in page.Items)
            {
                reply.Items.Add(new OrgPageItem
                {
                    Id = org.Id,
                    ParentId = org.ParentId,
                    Name = org.Name ?? string.Empty,
                    OrgCode = org.OrgCode ?? string.Empty,
                    Level = org.Level,
                    Enabled = org.Status == EmStatus.Enabled
                });
            }

            return reply;
        }
    }
}
