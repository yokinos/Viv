namespace Viv.SignGate.Core.Options
{
    /// <summary>
    /// 登录中心配置。绑定自 appsettings.json 的 <c>SignGateOption</c> 节点。
    ///
    /// 签发/验签密钥不在本节点：沿用宿主 <c>VivOptions.TokenOption</c> 的
    /// <c>PrivateKey</c> / <c>PublicKey</c> / <c>Issuer</c> / <c>Audience</c> / <c>ExpireMinutes</c>。
    /// </summary>
    public sealed class SignGateOptions
    {
        /// <summary>刷新令牌有效期（天）。刷新时滑动续期。默认 30。</summary>
        public int RefreshTokenDays { get; set; } = 30;

        /// <summary>
        /// 允许调用内部签发接口的身份提供方。每个 provider 同时声明允许代其签发的调用方服务名，
        /// 未列出的调用方即便通过内部签名校验也不能签发。
        /// </summary>
        public List<SignGateProviderOptions> Providers { get; set; } = [];
    }

    /// <summary>单个身份提供方（如 apex / herta）的签发授权配置。</summary>
    public sealed class SignGateProviderOptions
    {
        /// <summary>提供方名称，写入 token 的 <c>Provider</c> claim，大小写不敏感。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>允许以该 provider 名义调用内部签发接口的调用方服务名（<c>EnvOption.ServiceName</c>）。</summary>
        public List<string> CallerServices { get; set; } = [];
    }
}
