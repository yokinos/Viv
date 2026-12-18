using MessagePack;

namespace Viv.Apex.Proxy.Entity.Dto
{
    /// <summary>
    /// 客户端应用分页请求（线格式 DTO）。<c>[Key(n)]</c> 即 proto 字段号：
    /// 发出去之后不许改号、不许复用。
    /// </summary>
    [MessagePackObject]
    public sealed class GetClientAppPageRequest
    {
        /// <summary>页码，从 1 开始</summary>
        [Key(0)]
        public int PageIndex { get; set; }

        /// <summary>每页条数，服务端会做上下限收敛</summary>
        [Key(1)]
        public int PageSize { get; set; }
    }
}
