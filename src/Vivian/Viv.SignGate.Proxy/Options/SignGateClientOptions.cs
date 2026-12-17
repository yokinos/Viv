namespace Viv.SignGate.Proxy.Options
{
    /// <summary>
    /// 调用登录中心（SignGate）的客户端配置，绑定自宿主的 <c>SignGateClientOption</c> 节点。
    /// 调用方身份由宿主 <c>EnvOption.ServiceName</c> + <c>EnvOption.InternalToken</c> 签名给出，
    /// 必须落在 SignGate 对应 provider 的 <c>CallerServices</c> 白名单里。
    /// </summary>
    public sealed class SignGateClientOptions
    {
        public const string SectionName = "SignGateClientOption";

        /// <summary>登录中心地址，默认按 Aspire 服务名解析。</summary>
        public string BaseUrl { get; set; } = "http://viv-signgate-api";

        /// <summary>HTTP 超时（秒）。签发/刷新/注销走中心同步调用，超时不宜过长。默认 10。</summary>
        public int TimeoutSeconds { get; set; } = 10;
    }
}
