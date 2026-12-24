using Viv.Aspire.ServiceDefaults;
using Viv.Elysia.Filter;
using Viv.Engine.Hosting;
using Viv.Herta.Core.IService;
using Viv.Herta.Core.Service;
using Viv.Keke.Proxies;
using Viv.SignGate.Proxy;
using Viv.SignGate.Proxy.Options;

namespace Viv.Herta.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();
        builder.AddVivApi(mvc => mvc.Filters.Add<RequestFilterAttribute>());

        // 登录要校验 AppId：和连接准入问的是同一个查询（带 300 秒缓存）
        builder.Services.AddVivRpcProxies(builder.Configuration);

        // 登录/刷新/注销的 token 由登录中心签发
        builder.Services.Configure<SignGateClientOptions>(builder.Configuration.GetSection(SignGateClientOptions.SectionName));
        builder.Services.AddVivSignGateClient();

        builder.RunVivApi(app => app.MapDefaultEndpoints());
    }
}
