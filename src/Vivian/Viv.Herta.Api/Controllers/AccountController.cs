using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Engine.Abstractions;
using Viv.Herta.Core.Entity.Dto.Account;
using Viv.Herta.Core.Entity.Vo.Account;
using Viv.Herta.Core.IService;

namespace Viv.Herta.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AccountController : ControllerBase
    {
        private readonly IAccountService _accountService;

        public AccountController(IAccountService accountService)
        {
            _accountService = accountService;
        }

        [AllowAnonymous]
        [HttpPost("register")]
        public async Task<VivApiResult> RegisterAsync(HertaRegisterRequest request)
        {
            return await _accountService.RegisterAsync(request);
        }

        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<VivApiResult<HertaLoginOutput>> HertaLoginAsync(HertaLoginRequest request)
        {
            return await _accountService.HertaLoginAsync(request);
        }

        /// <summary>刷新令牌（经登录中心轮换）。</summary>
        [AllowAnonymous]
        [HttpPost("refresh")]
        public async Task<VivApiResult<HertaLoginOutput>> RefreshAsync(HertaRefreshRequest request)
        {
            return await _accountService.RefreshAsync(request);
        }

        /// <summary>注销（吊销登录中心会话）。</summary>
        [AllowAnonymous]
        [HttpPost("logout")]
        public async Task<VivApiResult> LogoutAsync(HertaLogoutRequest request)
        {
            return await _accountService.LogoutAsync(request);
        }
    }
}
