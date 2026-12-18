using MessagePack;

namespace Viv.Apex.Proxy.Entity.Vo
{
    [MessagePackObject]
    public sealed class ClientAppItem
    {
        [Key(0)]
        public long Id { get; set; }

        [Key(1)]
        public string AppKey { get; set; } = string.Empty;

        [Key(2)]
        public string Name { get; set; } = string.Empty;

        /// <summary>EmAppPlatform 的值</summary>
        [Key(3)]
        public int Platform { get; set; }

        /// <summary>EmClientStack 的值</summary>
        [Key(4)]
        public int ClientStack { get; set; }

        [Key(5)]
        public bool Enabled { get; set; }
    }
}
