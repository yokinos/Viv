using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.SignGate.Proxy.Contracts;
using Viv.SignGate.Proxy.Security;
using Viv.SignGate.Core.Service;
using Viv.Engine.Abstractions;
using Viv.Contracts.Abstractions.Options;

namespace Viv.SignGate.Api.Controllers
{
    /// <summary>
    /// 登录中心令牌接口：内部签发（provider 服务调用）、刷新、注销。
    /// 业务登录/凭据校验仍在各 provider；这里只签发统一令牌并维护会话。
    /// </summary>
    [Route("api/signgate/token")]
    [ApiController]
    public class TokenController : ControllerBase
    {
        private readonly ISignGateTokenService _tokens;
        private readonly VivInternalTokenOptions _internalToken;

        public TokenController(ISignGateTokenService tokens, VivInternalTokenOptions internalToken)
        {
            _tokens = tokens;
            _internalToken = internalToken;
        }

        /// <summary>
        /// 内部签发：仅接受通过 <c>x-request-token</c> 内部签名校验的服务调用。
        /// </summary>
        [AllowAnonymous]
        [HttpPost("internal/mint")]
        public async Task<VivApiResult> MintAsync(MintTokenRequest request)
        {
            if (!SignGateInternalAuth.TryAuthenticate(
                    name => Request.Headers[name].ToString(),
                    _internalToken.InternalToken,
                    out var caller))
            {
                return VivApiResult.Failed("未通过内部签名校验");
            }

            var result = await _tokens.MintAsync(request, caller, HttpContext.RequestAborted);
            return ToResult(result, "签发失败");
        }

        /// <summary>刷新令牌：轮换刷新令牌并重新签发访问令牌。</summary>
        [AllowAnonymous]
        [HttpPost("refresh")]
        public async Task<VivApiResult> RefreshAsync(RefreshTokenRequest request)
        {
            var result = await _tokens.RefreshAsync(request?.RefreshToken, HttpContext.RequestAborted);
            return ToResult(result, "登录凭证已失效，请重新登录");
        }

        /// <summary>注销：吊销刷新令牌所在会话。</summary>
        [AllowAnonymous]
        [HttpPost("logout")]
        public async Task<VivApiResult> LogoutAsync(LogoutRequest request)
        {
            var revoked = await _tokens.LogoutAsync(request?.RefreshToken, HttpContext.RequestAborted);
            return revoked ? VivApiResult.Success() : VivApiResult.Failed("登录凭证已失效");
        }

        private static VivApiResult ToResult(SignGateResult<SignGateTokenOutput> result, string fallbackError)
            => result.IsSuccess && result.Data is not null
                ? VivApiResult<SignGateTokenOutput>.Success(result.Data)
                : VivApiResult.Failed(result.Error ?? fallbackError);
    }
}
