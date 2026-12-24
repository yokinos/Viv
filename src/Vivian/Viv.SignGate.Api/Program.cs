using Viv.Aspire.ServiceDefaults;
using Viv.Engine.Hosting;
using Viv.SignGate.Core;
using Viv.SignGate.Core.Options;

namespace Viv.SignGate.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();
        builder.AddVivApi();

        // SignGate 专属配置（provider 与调用方白名单、刷新令牌有效期）；签发密钥仍走 VivOptions.TokenOption
        builder.Services.Configure<SignGateOptions>(builder.Configuration.GetSection("SignGateOption"));
        builder.Services.AddVivSignGate();

        builder.RunVivApi(app =>
        {
            app.MapDefaultEndpoints();
        });
    }
}
