using System.Text.Json;
using System.Text.Json.Serialization;
using Viv.Kinna.Contracts;

namespace Viv.Kinna.WebSockets
{
    /// <summary>
    /// 上行帧的源生成契约。每条心跳、确认、对齐都要反序列化一次，
    /// 类型是封闭的（字符串、长整型、长整型数组），不需要反射。
    ///
    /// 选项对齐 <see cref="JsonSerializerDefaults.Web"/>：驼峰、大小写不敏感、数字允许从字符串读。
    /// 下行不走这里。信封的 <c>args</c> 是 <c>object[]</c>，源生成按声明类型写，
    /// 业务载荷的运行时类型会被丢掉。
    /// </summary>
    [JsonSourceGenerationOptions(
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString)]
    [JsonSerializable(typeof(KinnaClientMessage))]
    internal partial class KinnaJsonContext : JsonSerializerContext;
}
