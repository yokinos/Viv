using Viv.Aspire.ServiceDefaults;
#if (IncludeElysia)
using Viv.Elysia.Extension;
using Viv.Elysia.Filter;
#endif
using Viv.Engine;

namespace Viv.Template.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();

#if (IncludeElysia)
        // 权限闸门启动期校验 + 操作日志过滤器（[VivRequireUserType] / [VivRequirePermission] 等）
        builder.Services.AddVivApiGates();
        builder.AddVivApi(mvc => mvc.Filters.AddElysiaFilter());
#else
        builder.AddVivApi();
#endif

        // 业务服务注册写在这里（模块装配由 VivOptions 配置驱动，自动扫描 DIOptions 规则）

        builder.RunVivApi(app =>
        {
            app.MapDefaultEndpoints();
        });
    }
}
