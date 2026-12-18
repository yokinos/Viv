using MagicOnion;
using MagicOnion.Server;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Proxy.Contracts;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Entity.Enums;
using CoreTenantPageRequest = Viv.Apex.Core.Entity.Dto.Tenant.TenantPageRequest;

namespace Viv.Apex.Api.Rpc
{
    /// <summary>
    /// 租户分页查询（MagicOnion 服务）。定时任务（Coser 的 TenantForeachBase）靠它遍历全部租户，
    /// 不把 AtTenant 抄一份到别的服务。验签与上下文水合在框架的 <c>VivIdentityFilter</c> 里完成。
    /// </summary>
    public sealed class ApexTenantQueryService : ServiceBase<IApexTenantQueryService>, IApexTenantQueryService
    {
        private readonly ITenantRepository _tenants;

        public ApexTenantQueryService(ITenantRepository tenants)
        {
            _tenants = tenants;
        }

        public async UnaryResult<GetTenantPageReply> GetTenantPageAsync(GetTenantPageRequest request)
        {
            // 分页参数在服务端再收敛一次（调用方也可能不收敛）
            var index = Math.Max(1, request.PageIndex);
            var size = Math.Clamp(request.PageSize, 1, 200);

            var page = await _tenants
                .GetTenantPagedListAsync(new CoreTenantPageRequest { PageIndex = index, PageSize = size })
                .ConfigureAwait(false);

            var reply = new GetTenantPageReply
            {
                TotalCount = (int)page.TotalCount,
                TotalPages = page.TotalPages
            };

            foreach (var tenant in page.Items)
            {
                reply.Items.Add(new TenantPageItem
                {
                    Id = tenant.Id,
                    OrgId = tenant.OrgId,
                    CompanyId = tenant.CompanyId,
                    TenantCode = tenant.Code ?? string.Empty,
                    Name = tenant.Name ?? string.Empty,
                    Enabled = tenant.Status == EmStatus.Enabled,
                    ExpireTime = tenant.ExpireTime
                });
            }

            return reply;
        }
    }
}
