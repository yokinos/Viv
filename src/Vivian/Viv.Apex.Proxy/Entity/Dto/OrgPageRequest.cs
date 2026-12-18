namespace Viv.Apex.Proxy.Entity.Dto
{
    /// <summary>组织分页请求。PageIndex 从 1 开始，PageSize 服务端会压到 1..200</summary>
    public sealed class OrgPageRequest
    {
        public int PageIndex { get; set; } = 1;

        public int PageSize { get; set; } = 20;
    }
}
