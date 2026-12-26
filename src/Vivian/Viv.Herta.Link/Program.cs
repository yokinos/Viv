using Viv.Aspire.ServiceDefaults;
using Viv.Elysia.Filter;
using Viv.Engine.Hosting;
using Viv.Herta.Link.Adapters;
using Viv.Keke.Proxies;
using Viv.Kinna.Extensions;
using Viv.Kinna.Hosting;
using Viv.Log;
using Viv.Nana;

namespace Viv.Herta.Link;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();
        builder.AddVivApi(mvc => mvc.Filters.Add<RequestFilterAttribute>());

        // 程序集级自动装配：扫描本程序集里所有 KinnaHubBase<Self> 的 Hub（ChatHub、LineHub…），
        // 逐个装核心 + SignalR + 原生 WebSocket + 推送器，并把身份解析和准入统一闭合到 Herta 实现。
        // 身份和准入必须是 Herta 的实现而不是框架默认值 —— 两套传输共用同一张连接表，
        // 换传输不能换判定，否则小程序那条路就成了绕过 Apex 应用校验的口子。
        // 漏继承基类的 Hub 扫不到（启动告警），漏换准入由端口守卫启动期拒绝。
        builder.Services.AddKinnaFromAssembly<HertaKinnaAssembly>(options =>
        {
            options.IdentityResolver = typeof(HertaIdentityResolver<>);
            options.Admission = typeof(HertaKinnaAdmission<>);
        });

        // 准入问 Apex，不维护本地白名单
        builder.Services.AddVivRpcProxies(builder.Configuration);

        builder.RunVivApi(app =>
        {
            app.MapDefaultEndpoints();

            // 按 AddKinna<THub>() 注册过的 Hub 清单统一挂端点：SignalR + 原生 WebSocket 一起映射。
            // 新增 Hub 只要写 Hub 类，这里不用动；具体路径来自 VivOptions:KinnaOption:Hubs
            // （HubName 对应项），各传输仍按自己的开关决定是否生效
            app.MapKinnaHubs();
        });
    }
}
