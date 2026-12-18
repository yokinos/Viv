using MessagePack;

namespace Viv.Apex.Proxy.Entity.Dto
{
    /// <summary>
    /// 客户端应用校验请求（线格式 DTO）。<c>[Key(n)]</c> 就是 proto 的字段号：
    /// <b>发出去之后不许改号、不许复用</b>，删除字段时把号空着（等价 proto 的 reserved）。
    /// </summary>
    [MessagePackObject]
    public sealed class ValidateClientAppRequest
    {
        /// <summary>客户端应用 Id，对应 AtClientApp.Id</summary>
        [Key(0)]
        public long AppId { get; set; }

        /// <summary>
        /// 归属主体 Id：<c>UserType</c> 为 OrgUser / CompanyUser 时填 AtOrg.Id / AtCompany.Id，
        /// TenantUser / EndUser 填 AtTenant.Id。
        /// <b>Master 也照填</b>——它必须落在某个租户下才有租户上下文，但服务端不会拿它查授权。
        /// </summary>
        [Key(4)]
        public long SubjectId { get; set; }

        /// <summary>
        /// <c>Viv.Entity.Enums.EmUserType</c> 的值。
        /// <b>-1 表示「只校验应用本身，不做归属校验」</b>，供连接准入这类手上没有用户类型的场景使用。
        /// 默认值必须是 -1 而不是 0：0 是 Master，未赋值时会被当成「免校验」。
        /// </summary>
        [Key(5)]
        public int UserType { get; set; } = -1;
    }
}
