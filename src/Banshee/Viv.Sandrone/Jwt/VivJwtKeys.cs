using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Viv.Contracts.Abstractions.Options;

namespace Viv.Contracts.Models
{
    /// <summary>
    /// <see cref="TokenOptions"/> → JWT 签名/验签密钥的唯一解析处，签发端与验签端共用。
    /// 框架只支持非对称签名（RS256）：登录中心持有私钥，网关与下游只配公钥。
    ///
    /// RSA 密钥按 PEM 文本进程内缓存：<c>JwtTokenService</c> 是 Scoped，
    /// 每请求重新 ImportFromPem 摊不开成本，缓存后的 <see cref="RSA"/> 实例只读可线程共享。
    /// </summary>
    public static class VivJwtKeys
    {
        /// <summary>未配置 <see cref="TokenOptions.KeyId"/> 时的默认 kid，签发与 JWKS 共用。</summary>
        public const string DefaultKeyId = "default";

        private static readonly ConcurrentDictionary<string, RSA> RsaCache = new(StringComparer.Ordinal);

        public static string ResolveKeyId(TokenOptions options)
            => string.IsNullOrWhiteSpace(options.KeyId) ? DefaultKeyId : options.KeyId.Trim();

        /// <summary>生成签名密钥：只认 <see cref="TokenOptions.PrivateKey"/>；未配置返回 null。</summary>
        public static SecurityKey? CreateSigningKey(TokenOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.PrivateKey)) return null;
            return new RsaSecurityKey(GetRsa(options.PrivateKey)) { KeyId = ResolveKeyId(options) };
        }

        /// <summary>
        /// 验签密钥集合：优先用 <see cref="TokenOptions.PublicKey"/>；
        /// 只配了私钥的宿主（登录中心本地验签）回落到私钥的公钥部分。
        /// </summary>
        public static IReadOnlyList<SecurityKey> CreateValidationKeys(TokenOptions options)
        {
            var rsaPem = !string.IsNullOrWhiteSpace(options.PublicKey)
                ? options.PublicKey
                : !string.IsNullOrWhiteSpace(options.PrivateKey) ? options.PrivateKey : null;

            if (rsaPem is null) return [];

            return [new RsaSecurityKey(GetRsa(rsaPem)) { KeyId = ResolveKeyId(options) }];
        }

        /// <summary>当前配置允许的算法集合：只允许 RS256，避免算法混淆。</summary>
        public static IReadOnlyList<string> CreateValidAlgorithms(TokenOptions options)
            => CreateValidationKeys(options).Count > 0
                ? [SecurityAlgorithms.RsaSha256]
                : [];

        /// <summary>解析 PEM（公钥 SPKI 或私钥 PKCS#8/PKCS#1），按原文缓存 RSA 实例。</summary>
        public static RSA GetRsa(string pem)
        {
            var normalized = pem.Trim();
            return RsaCache.GetOrAdd(normalized, static value =>
            {
                var rsa = RSA.Create();
                rsa.ImportFromPem(value);
                return rsa;
            });
        }
    }
}
