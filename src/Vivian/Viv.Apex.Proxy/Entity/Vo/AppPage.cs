namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>应用分页结果</summary>
    public sealed record AppPage(IReadOnlyList<AppItem> Items, long TotalCount, int TotalPages);
}
