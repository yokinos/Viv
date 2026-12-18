using MessagePack;

namespace Viv.Apex.Proxy.Entity.Vo
{
    [MessagePackObject]
    public sealed class OrgPageItem
    {
        [Key(0)]
        public long Id { get; set; }

        [Key(1)]
        public long ParentId { get; set; }

        [Key(2)]
        public string Name { get; set; } = string.Empty;

        [Key(3)]
        public string OrgCode { get; set; } = string.Empty;

        [Key(4)]
        public int Level { get; set; }

        [Key(5)]
        public bool Enabled { get; set; }
    }
}
