using Microsoft.Extensions.DependencyInjection;
using Viv.Keke.Http;

namespace Viv.Keke
{
    public static class KekeRegister
    {
        public static void Initialize(IServiceCollection services, KekeOptions options)
        {
            if (options.EnableHttp)
            {
                services.AddHttpClient();
                services.AddScoped<IVivHttpService, VivHttpClient>();
            }
        }
    }
}
