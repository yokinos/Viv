using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Apex.Proxy.Ports;
using Viv.Contracts.Abstractions;

namespace Viv.Coser.Api.Core
{
    /// <summary>
    /// 遍历组织。数据在 Apex，Coser 没有自己的库，所以走 RPC 分页查。
    /// </summary>
    public abstract class OrgForeachBase : CoserForeachBase<OrgItem>
    {
        private readonly IProxyApexOrgService _apexOrgs;

        protected OrgForeachBase(IVivContext context, IProxyApexOrgService apexOrgs) : base(context)
        {
            _apexOrgs = apexOrgs ?? throw new ArgumentNullException(nameof(apexOrgs));
        }

        /// <summary>从第 1 页遍历全部组织，默认每页 100 条（服务端上限 200）</summary>
        public Task ForeachAllAsync(int pageSize = 100, CancellationToken cancellationToken = default)
            => ForeachAsync(
                pageIndex: 1,
                pageSize,
                async (index, size, token) =>
                {
                    var page = await _apexOrgs
                        .GetOrgPageAsync(new OrgPageRequest { PageIndex = index, PageSize = size }, token)
                        .ConfigureAwait(false);

                    return new PagedItems<OrgItem>(page.Items, page.TotalPages, page.TotalCount);
                },
                cancellationToken);
    }
}
