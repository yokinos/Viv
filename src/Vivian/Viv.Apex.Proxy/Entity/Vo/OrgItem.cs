namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>组织摘要，只带调用方用得上的字段</summary>
    public sealed record OrgItem(long Id, long ParentId, string? Name, string OrgCode, int Level, bool Enabled);
}
