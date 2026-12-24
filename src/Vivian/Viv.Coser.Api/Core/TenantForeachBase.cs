using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Apex.Proxy.Ports;
using Viv.Contracts.Abstractions;

namespace Viv.Coser.Api.Core
{
    /// <summary>
    /// 遍历租户。数据在 Apex，Coser 没有自己的库，所以走 RPC 分页查。
    /// </summary>
    public abstract class TenantForeachBase : CoserForeachBase<TenantItem>
    {
        private readonly IProxyApexTenantService _apexTenants;

        protected TenantForeachBase(IVivContext context, IProxyApexTenantService apexTenants) : base(context)
        {
            _apexTenants = apexTenants ?? throw new ArgumentNullException(nameof(apexTenants));
        }

        /// <summary>从第 1 页遍历全部租户，默认每页 100 条（服务端上限 200）</summary>
        public Task ForeachAllAsync(int pageSize = 100, CancellationToken cancellationToken = default)
            => ForeachAsync(
                pageIndex: 1,
                pageSize,
                async (index, size, token) =>
                {
                    var page = await _apexTenants
                        .GetTenantPageAsync(new TenantPageRequest { PageIndex = index, PageSize = size }, token)
                        .ConfigureAwait(false);

                    return new PagedItems<TenantItem>(page.Items, page.TotalPages, page.TotalCount);
                },
                cancellationToken);
    }
}
