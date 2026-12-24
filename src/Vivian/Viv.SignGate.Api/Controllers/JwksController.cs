using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Contracts.Abstractions.Options;
using Viv.SignGate.Core.Security;

namespace Viv.SignGate.Api.Controllers
{
    /// <summary>公钥发布端点：网关与下游按 kid 取公钥验签，私钥不离开登录中心。</summary>
    [ApiController]
    public class JwksController : ControllerBase
    {
        private readonly TokenOptions _tokenOptions;

        public JwksController(TokenOptions tokenOptions)
        {
            _tokenOptions = tokenOptions;
        }

        [AllowAnonymous]
        [HttpGet("/.well-known/jwks.json")]
        public IActionResult Get()
        {
            var document = SignGateJwks.Build(_tokenOptions);
            return document is null ? NotFound() : Ok(document);
        }
    }
}
