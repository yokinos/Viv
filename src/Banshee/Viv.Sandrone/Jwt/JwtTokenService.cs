using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Exceptions;
using Viv.Contracts.Abstractions.Models;
using Viv.Contracts.Abstractions.Options;
using Viv.Contracts.Models;
using Viv.Delusion;
using Viv.Delusion.Extension;

namespace Viv.Sandrone.Impl
{
    /// <summary>
    /// JWT 令牌服务实现（基于微软官方包）。
    /// 只支持非对称签名（RS256）：配了 <see cref="TokenOptions.PrivateKey"/> 可签发；
    /// 配了 <see cref="TokenOptions.PublicKey"/> 可验签（只配私钥的登录中心也可用私钥公钥部分验签）。
    /// </summary>
    public class JwtTokenService : ITokenService
    {
        // JwtSecurityTokenHandler 线程安全（ValidateToken/ReadJwtToken），缓存避免每请求 new 分配
        private static readonly JwtSecurityTokenHandler Handler = new();

        private readonly TokenOptions _options;
        private readonly SigningCredentials? _signingCredentials;
        private readonly TokenValidationParameters _validationParameters;

        public JwtTokenService(IOptions<TokenOptions> options)
        {
            _options = options.Value;

            var signingKey = VivJwtKeys.CreateSigningKey(_options);
            var validationKeys = VivJwtKeys.CreateValidationKeys(_options);
            if (signingKey is null && validationKeys.Count == 0)
            {
                throw new ArgumentNullException(nameof(_options.PublicKey),
                    "JWT 签名/验签密钥不能为空：需配置 PublicKey（验签）或 PrivateKey（仅登录中心签发）！");
            }

            // 签发密钥只在 GenerateToken 里使用；只验签的宿主（网关/下游）可以为 null
            if (signingKey is not null)
            {
                _signingCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);
            }

            // 验证参数一次性构建并复用（ValidateToken/ParseToken 共用，避免每请求 new TokenValidationParameters）
            _validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _options.Issuer,
                ValidateAudience = true,
                ValidAudience = _options.Audience,
                ValidateLifetime = true,
                IssuerSigningKeys = validationKeys,
                ValidAlgorithms = VivJwtKeys.CreateValidAlgorithms(_options),
                ClockSkew = TimeSpan.Zero // 关闭时钟偏移容错，严格校验过期时间
            };
        }

        public string GenerateToken(TokenPayload payload)
        {
            ArgumentNullException.ThrowIfNull(payload);
            if (_signingCredentials is null)
            {
                throw new InvalidOperationException("当前宿主未配置签名私钥（PrivateKey），不能签发令牌。");
            }

            // 构建Claims（JWT载荷）
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, payload.UserId.ToString(CultureInfo.InvariantCulture)),
                new(JwtRegisteredClaimNames.Name, payload.UserName),
                new(JwtRegisteredClaimNames.Iss, _options.Issuer),
                new(JwtRegisteredClaimNames.Aud, _options.Audience),
                new(JwtRegisteredClaimNames.Exp, DateTimeOffset.UtcNow.AddMinutes(_options.ExpireMinutes).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
                new(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture))
            };

            // Viv 上下文 Claims：网关验签后透传给下游的 x-viv-appid / x-viv-subjectid 头
            if (payload.AppId > 0)
            {
                claims.Add(new Claim(VivClaimTypes.AppId, payload.AppId.ToString(CultureInfo.InvariantCulture)));
            }

            if (payload.SubjectId > 0)
            {
                claims.Add(new Claim(VivClaimTypes.SubjectId, payload.SubjectId.ToString(CultureInfo.InvariantCulture)));
            }

            // 身份中心声明：provider 标明 UserId 所属账号体系；sid 定位会话（刷新/注销）
            if (!string.IsNullOrWhiteSpace(payload.Provider))
            {
                claims.Add(new Claim(VivClaimTypes.Provider, payload.Provider));
            }

            if (!string.IsNullOrWhiteSpace(payload.SessionId))
            {
                claims.Add(new Claim(VivClaimTypes.SessionId, payload.SessionId));
            }

            // 添加角色Claims
            foreach (var role in payload.Roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            // 添加自定义扩展字段
            foreach (var kv in payload.Extensions)
            {
                claims.Add(new Claim(kv.Key, kv.Value));
            }

            // 生成JWT Token
            var token = new JwtSecurityToken(
                issuer: _options.Issuer,
                audience: _options.Audience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(_options.ExpireMinutes),
                signingCredentials: _signingCredentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public bool ValidateToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;

            try
            {
                // 验证Token（验证失败会抛出异常）
                Handler.ValidateToken(token, _validationParameters, out _);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public TokenPayload? ParseToken(string token)
        {
            try
            {
                // 单次验证：ValidateToken 内部完成验签+过期校验，成功即取回已验证的 JwtSecurityToken，
                // 不再二次 ValidateToken + ReadJwtToken（旧实现每次 Parse 都做 2 次验证、分配 2 个 handler）。
                _ = Handler.ValidateToken(token, _validationParameters, out var validatedToken);
                if (validatedToken is not JwtSecurityToken jwtToken)
                {
                    throw new InvalidTokenException("JWT令牌格式不正确！");
                }

                // 解析核心字段
                var payload = new TokenPayload
                {
                    UserId = (jwtToken.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value).As<long>(),
                    UserName = jwtToken.Claims.First(c => c.Type == JwtRegisteredClaimNames.Name).Value,
                    Roles = jwtToken.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToList()
                };

                // 解析 Viv 上下文 Claims（AppId / SubjectId），缺失时默认 0
                payload.AppId = jwtToken.Claims.FirstOrDefault(c => c.Type == VivClaimTypes.AppId)?.Value.As<long>() ?? 0;
                payload.SubjectId = jwtToken.Claims.FirstOrDefault(c => c.Type == VivClaimTypes.SubjectId)?.Value.As<long>() ?? 0;

                // 身份中心声明
                payload.Provider = jwtToken.Claims.FirstOrDefault(c => c.Type == VivClaimTypes.Provider)?.Value;
                payload.SessionId = jwtToken.Claims.FirstOrDefault(c => c.Type == VivClaimTypes.SessionId)?.Value;

                // 解析自定义扩展字段（排除内置Claim）
                var builtInClaims = new[]
                {
                    JwtRegisteredClaimNames.Sub, JwtRegisteredClaimNames.Name, ClaimTypes.Role,
                    JwtRegisteredClaimNames.Iss, JwtRegisteredClaimNames.Aud, JwtRegisteredClaimNames.Exp,
                    JwtRegisteredClaimNames.Iat, VivClaimTypes.AppId, VivClaimTypes.SubjectId,
                    VivClaimTypes.Provider, VivClaimTypes.SessionId
                };
                foreach (var claim in jwtToken.Claims.Where(c => !builtInClaims.Contains(c.Type)))
                {
                    payload.Extensions.Add(claim.Type, claim.Value);
                }

                return payload;
            }
            catch (InvalidTokenException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 验签/过期/格式等任一失败都在这里兜成 InvalidTokenException（对外契约不变）
                throw new InvalidTokenException("JWT令牌无效或已过期！", ex);
            }
        }

        public TokenOptions GetOptions()
        {
            return _options;
        }
    }
}
