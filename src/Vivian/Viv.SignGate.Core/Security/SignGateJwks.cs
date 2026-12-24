using System.Security.Cryptography;
using Viv.Contracts.Abstractions.Options;

namespace Viv.SignGate.Core.Security
{
    /// <summary>JWKS 文档模型（属性名经 Newtonsoft 驼峰序列化为 kty/use/alg/kid/n/e）。</summary>
    public sealed class SignGateJwksDocument
    {
        public List<SignGateJwksKey> Keys { get; set; } = [];
    }

    public sealed class SignGateJwksKey
    {
        public string Kty { get; set; } = "RSA";

        public string Use { get; set; } = "sig";

        public string Alg { get; set; } = "RS256";

        public string Kid { get; set; } = "default";

        public string N { get; set; } = string.Empty;

        public string E { get; set; } = string.Empty;
    }

    /// <summary>
    /// 由 TokenOptions 公钥生成标准 JWKS 文档（<c>/.well-known/jwks.json</c>）。
    /// 只暴露公钥参数（n/e）与 kid，私钥不离开登录中心。
    /// </summary>
    public static class SignGateJwks
    {
        public static SignGateJwksDocument? Build(TokenOptions tokenOptions)
        {
            ArgumentNullException.ThrowIfNull(tokenOptions);

            var pem = !string.IsNullOrWhiteSpace(tokenOptions.PublicKey)
                ? tokenOptions.PublicKey
                : tokenOptions.PrivateKey;
            if (string.IsNullOrWhiteSpace(pem)) return null;

            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem.Trim());
            var parameters = rsa.ExportParameters(includePrivateParameters: false);
            if (parameters.Modulus is null || parameters.Exponent is null) return null;

            return new SignGateJwksDocument
            {
                Keys =
                [
                    new SignGateJwksKey
                    {
                        Kid = Viv.Contracts.Models.VivJwtKeys.ResolveKeyId(tokenOptions),
                        N = Base64Url(parameters.Modulus),
                        E = Base64Url(parameters.Exponent),
                    }
                ]
            };
        }

        internal static string Base64Url(byte[] bytes)
            => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
