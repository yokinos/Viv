namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>租户分页结果</summary>
    public sealed record TenantPage(IReadOnlyList<TenantItem> Items, long TotalCount, int TotalPages);
}
