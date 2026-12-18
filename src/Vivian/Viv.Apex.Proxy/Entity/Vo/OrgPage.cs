namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>组织分页结果</summary>
    public sealed record OrgPage(IReadOnlyList<OrgItem> Items, long TotalCount, int TotalPages);
}
