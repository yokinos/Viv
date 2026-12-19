using Viv.Contracts;
using Viv.Contracts.Interface;

namespace Viv.SignGate.Proxy.Security
{
    /// <summary>
    /// 登录中心内部签发接口的服务间认证：复用框架的 <see cref="VivRequestToken"/>（HMAC-SHA256）
    /// 与 <c>EnvOption.InternalToken</c>，身份头为 <c>x-viv-servicename</c> + <c>x-request-token</c>。
    /// 固定把 AppId/SubjectId/UserId/HolderId 填 <c>"0"</c>，只签服务名与时间戳；
    /// 未配置 InternalToken 时一律拒绝（失败闭合）。
    /// </summary>
    public static class SignGateInternalAuth
    {
        private const string NoValue = "0";

        /// <summary>构造调用内部签发接口需要的请求头。</summary>
        public static IReadOnlyDictionary<string, string> CreateHeaders(string serviceName, string internalToken)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
                throw new ArgumentException("服务名不能为空", nameof(serviceName));
            if (string.IsNullOrWhiteSpace(internalToken))
                throw new ArgumentException("内部签名密钥不能为空", nameof(internalToken));

            var trimmedName = serviceName.Trim();
            var signature = VivRequestToken.Sign(NoValue, NoValue, NoValue, trimmedName, string.Empty, internalToken);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [VivHeaderContract.ServiceName] = trimmedName,
                [VivHeaderContract.InnerRequestToken] = signature,
            };
        }

        /// <summary>验签并取出调用方服务名。</summary>
        public static bool TryAuthenticate(Func<string, string?> readHeader, string? internalToken, out string serviceName)
        {
            ArgumentNullException.ThrowIfNull(readHeader);
            serviceName = string.Empty;

            if (string.IsNullOrWhiteSpace(internalToken)) return false;

            var name = readHeader(VivHeaderContract.ServiceName)?.Trim();
            var signature = readHeader(VivHeaderContract.InnerRequestToken);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(signature)) return false;

            if (!VivRequestToken.TryVerify(signature, NoValue, NoValue, NoValue, name, string.Empty, internalToken))
            {
                return false;
            }

            serviceName = name;
            return true;
        }
    }
}
