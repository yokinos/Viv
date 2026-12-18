using MessagePack;

namespace Viv.Apex.Proxy.Entity.Vo
{
    /// <summary>
    /// 客户端应用校验结果（线格式 DTO）。<c>[Key(n)]</c> 即 proto 字段号：
    /// 发出去之后不许改号、不许复用。
    /// </summary>
    [MessagePackObject]
    public sealed class ValidateClientAppReply
    {
        [Key(0)]
        public bool Exists { get; set; }

        [Key(1)]
        public bool Enabled { get; set; }

        [Key(2)]
        public string Name { get; set; } = string.Empty;

        /// <summary>不可用时的原因，可直接写进日志</summary>
        [Key(3)]
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// 调用方是否可以放行：应用存在、启用，且（请求带了归属信息时）该主体确实被授权。
        /// 与 <see cref="Enabled"/> 分开是因为「应用被禁用」和「这个主体没买这个应用」是两回事，
        /// 混用一个字段会让日志看不出该找谁。
        /// </summary>
        [Key(4)]
        public bool Allowed { get; set; }
    }
}
