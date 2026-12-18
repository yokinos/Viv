namespace Viv.Apex.Proxy.Entity.Dto
{
    /// <summary>应用分页请求。PageIndex 从 1 开始，PageSize 服务端会压到 1..200</summary>
    public sealed class AppPageRequest
    {
        public int PageIndex { get; set; } = 1;

        public int PageSize { get; set; } = 20;

        /// <summary>关键字，匹配名称或 AppKey</summary>
        public string? Keyword { get; set; }
    }
}
