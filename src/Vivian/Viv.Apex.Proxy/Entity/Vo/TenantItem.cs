namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>租户摘要，只带调用方用得上的字段</summary>
    public sealed record TenantItem(
        long Id,
        long OrgId,
        long? CompanyId,
        string? Name,
        string TenantCode,
        bool Enabled,
        DateTime? ExpireTime);
}
