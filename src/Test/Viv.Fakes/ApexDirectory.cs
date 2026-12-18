using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Apex.Proxy.Ports;

namespace Viv.Fakes;

/// <summary>
/// 组织分页查询替身：数据集由 <see cref="Orgs"/> / <see cref="TotalCount"/> 摆布，按 PageIndex/PageSize 切片。
/// </summary>
public sealed class StubApexOrgService : IProxyApexOrgService
{
    /// <summary>分页查询返回的全量数据，按 PageIndex/PageSize 切片</summary>
    public List<OrgItem> Orgs { get; } = new();

    /// <summary>总数。不设置时取 <see cref="Orgs"/> 的条数</summary>
    public long? TotalCount { get; set; }

    public int PageCalls { get; private set; }

    public OrgPageRequest? LastRequest { get; private set; }

    public Task<OrgPage> GetOrgPageAsync(OrgPageRequest request, CancellationToken cancellationToken = default)
    {
        PageCalls++;
        LastRequest = request;

        var index = Math.Max(1, request.PageIndex);
        var size = Math.Max(1, request.PageSize);
        var total = TotalCount ?? Orgs.Count;
        var totalPages = (int)Math.Ceiling(total / (double)size);
        var items = Orgs.Skip((index - 1) * size).Take(size).ToList();

        return Task.FromResult(new OrgPage(items, total, totalPages));
    }
}

/// <summary>
/// 租户分页查询替身：数据集由 <see cref="Tenants"/> / <see cref="TotalCount"/> 摆布，按 PageIndex/PageSize 切片。
/// </summary>
public sealed class StubApexTenantService : IProxyApexTenantService
{
    /// <summary>分页查询返回的全量数据，按 PageIndex/PageSize 切片</summary>
    public List<TenantItem> Tenants { get; } = new();

    /// <summary>总数。不设置时取 <see cref="Tenants"/> 的条数</summary>
    public long? TotalCount { get; set; }

    public int PageCalls { get; private set; }

    public TenantPageRequest? LastRequest { get; private set; }

    public Task<TenantPage> GetTenantPageAsync(TenantPageRequest request, CancellationToken cancellationToken = default)
    {
        PageCalls++;
        LastRequest = request;

        var index = Math.Max(1, request.PageIndex);
        var size = Math.Max(1, request.PageSize);
        var total = TotalCount ?? Tenants.Count;
        var totalPages = (int)Math.Ceiling(total / (double)size);
        var items = Tenants.Skip((index - 1) * size).Take(size).ToList();

        return Task.FromResult(new TenantPage(items, total, totalPages));
    }
}
