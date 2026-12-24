using System;
using System.Collections.Generic;
using System.Text;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Contracts.Abstractions.Options
{
    public class TokenOptions
    {
        /// <summary>
        /// 总开关。<c>false</c> = 不签发/校验自己的令牌，<c>ITokenService</c> 回落 <c>NoneTokenService</c>；
        /// 节点本身仍可注入，读配置不受影响。
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 当前使用的令牌类型
        /// </summary>
        public TokenType TokenType { get; set; } = TokenType.Jwt;

        /// <summary>
        /// 非对称签名公钥（PEM，SPKI/RSA PUBLIC KEY）。网关与下游服务配置此项做 RS256 验签，
        /// 不持有私钥；不配置则本宿主无法验签。
        /// </summary>
        public string PublicKey { get; set; } = string.Empty;

        /// <summary>
        /// 非对称签名私钥（PEM，PKCS#8/RSA PRIVATE KEY）。配置后 <c>GenerateToken</c> 走 RS256。
        /// <b>只配在登录中心（SignGate）</b>，下游和网关只配 <see cref="PublicKey"/>。
        /// </summary>
        public string? PrivateKey { get; set; }

        /// <summary>
        /// 非对称密钥标识（JWT header 的 <c>kid</c> 与 JWKS 的 <c>kid</c>）。缺省用 <c>default</c>。
        /// </summary>
        public string? KeyId { get; set; }

        /// <summary>
        /// Token过期时间（分钟）
        /// </summary>
        public int ExpireMinutes { get; set; } = 120;

        /// <summary>
        /// 发行方
        /// </summary>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>
        /// 受众
        /// </summary>
        public string Audience { get; set; } = string.Empty;
    }
}
