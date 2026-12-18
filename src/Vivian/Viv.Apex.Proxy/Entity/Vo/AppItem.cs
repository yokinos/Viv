namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>应用摘要，只带调用方用得上的字段</summary>
    public sealed record AppItem(long Id, string AppKey, string? Name, bool Enabled);
}
