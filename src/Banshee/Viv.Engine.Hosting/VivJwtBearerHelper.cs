using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System;
using Viv.Contracts.Abstractions.Options;
using Viv.Contracts.Abstractions.Models;
using Viv.Contracts.Models;

namespace Viv.Engine.Hosting
{
    /// <summary>
    /// JwtBearer 验签注册，网关与下游服务共用。
    /// 密钥/发行方/受众来自 appsettings.json 的 VivOptions.TokenOption：
    /// 下游与网关只配 <c>PublicKey</c> 验 RS256；登录中心持有私钥，不参与验签注册。
    /// </summary>
    public static class VivJwtBearerHelper
    {
        /// <summary>
        /// 这份配置能不能撑起 JwtBearer 注册（<c>TokenOption</c> 存在且配置了 <c>PublicKey</c>）。
        /// </summary>
        public static bool CanRegister(TokenOptions? tokenOptions)
            => tokenOptions != null && !string.IsNullOrWhiteSpace(tokenOptions.PublicKey);

        /// <summary>
        /// 从 TokenOption 注册 JwtBearer 验签（公钥 / 对称密钥，支持并存）。
        /// </summary>
        /// <param name="services">服务集合</param>
        /// <param name="tokenOptions">TokenOption；为 null 或未配任何密钥时：
        /// throwIfMissing 为 true 则抛异常（网关必需），为 false 则跳过注册（下游无 TokenOption 时保持匿名）</param>
        /// <param name="configureJwt">微调 JwtBearerOptions（events、挑战头等）</param>
        /// <param name="throwIfMissing">TokenOption 缺失时是否抛异常</param>
        /// <returns>是否成功注册了 JwtBearer 鉴权（TokenOption 缺失且未要求抛异常时返回 false）</returns>
        public static bool ConfigureJwtBearer(
            IServiceCollection services,
            TokenOptions? tokenOptions,
            Action<JwtBearerOptions>? configureJwt = null,
            bool throwIfMissing = true)
        {
            if (!CanRegister(tokenOptions))
            {
                if (throwIfMissing)
                {
                    throw new InvalidOperationException("需要配置 appsettings.json 的 VivOptions.TokenOption 节点（PublicKey、Issuer、Audience），用于 JwtBearer 验签。");
                }
                return false;
            }

            // CanRegister 判过就不可能是 null；这里收窄成局部非空变量，后面几处不必再各写一个 !
            var token = tokenOptions!;
            var validationKeys = VivJwtKeys.CreateValidationKeys(token);
            var validAlgorithms = VivJwtKeys.CreateValidAlgorithms(token);
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.RequireHttpsMetadata = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = token.Issuer,
                        ValidateAudience = true,
                        ValidAudience = token.Audience,
                        ValidateLifetime = true,
                        IssuerSigningKeys = validationKeys,
                        ValidAlgorithms = validAlgorithms,
                        ClockSkew = TimeSpan.Zero // 关闭时钟偏移容错，严格校验过期时间
                    };
                    configureJwt?.Invoke(options);
                });

            services.AddAuthorization();
            return true;
        }
    }
}
