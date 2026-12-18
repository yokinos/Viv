namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>准入结果。拒绝时 Reason 直接写日志</summary>
    public readonly record struct AppCheckResult(bool Allowed, string Reason)
    {
        public static AppCheckResult Ok() => new(true, string.Empty);

        public static AppCheckResult Denied(string reason) => new(false, reason);
    }
}
