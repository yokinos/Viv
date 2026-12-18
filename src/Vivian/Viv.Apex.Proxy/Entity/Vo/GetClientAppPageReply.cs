using MessagePack;

namespace Viv.Apex.Proxy.Entity.Vo
{
    [MessagePackObject]
    public sealed class GetClientAppPageReply
    {
        [Key(0)]
        public int TotalCount { get; set; }

        [Key(1)]
        public int TotalPages { get; set; }

        [Key(2)]
        public List<ClientAppItem> Items { get; set; } = [];
    }
}
