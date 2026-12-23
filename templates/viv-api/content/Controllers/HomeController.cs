using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Viv.Engine;

namespace Viv.Template.Api.Controllers;

/// <summary>最小示例控制器：返回统一信封 VivApiResult。不需要就删掉。</summary>
[ApiController]
public class HomeController : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("/")]
    public VivApiResult Index()
        => VivApiResult.ApiResult(ApiResultCode.Success, "Viv API is running");
}
