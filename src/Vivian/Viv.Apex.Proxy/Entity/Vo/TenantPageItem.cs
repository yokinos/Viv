using MessagePack;

namespace Viv.Apex.Proxy.Entity.Vo
{
    [MessagePackObject]
    public sealed class TenantPageItem
    {
        [Key(0)]
        public long Id { get; set; }

        [Key(1)]
        public long OrgId { get; set; }

        [Key(2)]
        public long? CompanyId { get; set; }

        [Key(3)]
        public string TenantCode { get; set; } = string.Empty;

        [Key(4)]
        public string Name { get; set; } = string.Empty;

        /// <summary>人工开关是否为启用；到期与否看 <see cref="ExpireTime"/></summary>
        [Key(5)]
        public bool Enabled { get; set; }

        /// <summary>到期时间，null 表示永久有效</summary>
        [Key(6)]
        public DateTime? ExpireTime { get; set; }
    }
}
