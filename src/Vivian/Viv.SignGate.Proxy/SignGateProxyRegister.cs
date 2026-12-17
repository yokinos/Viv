using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Viv.SignGate.Proxy.Clients;
using Viv.SignGate.Proxy.Options;

namespace Viv.SignGate.Proxy
{
    /// <summary>
    /// 业务宿主接入登录中心的客户端装配。宿主先把 <see cref="SignGateClientOptions"/>
    /// （<c>SignGateClientOption</c> 节点）配置进 DI，再调 <see cref="AddVivSignGateClient"/>。
    /// </summary>
    public static class SignGateProxyRegister
    {
        /// <summary>
        /// 注册 <see cref="ISignGateClient"/>（内部签发 / 刷新 / 注销）。
        /// 走 IHttpClientFactory，自动接入 Aspire 服务发现与 HttpClient 遥测。
        /// </summary>
        public static IServiceCollection AddVivSignGateClient(this IServiceCollection services)
        {
            services.AddHttpClient<ISignGateClient, SignGateClient>((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<SignGateClientOptions>>().Value;
                if (string.IsNullOrWhiteSpace(options.BaseUrl))
                {
                    throw new InvalidOperationException("SignGateClientOption.BaseUrl 未配置");
                }

                client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds));
            });
            return services;
        }
    }
}
