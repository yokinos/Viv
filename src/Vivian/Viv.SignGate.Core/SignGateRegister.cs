using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Viv.SignGate.Core.Service;
using Viv.SignGate.Core.Sessions;

namespace Viv.SignGate.Core
{
    /// <summary>
    /// 登录中心装配。宿主在 <c>AddVivApi</c> 之后调用，并自行绑定 <c>SignGateOptions</c>。
    /// </summary>
    public static class SignGateRegister
    {
        public static IServiceCollection AddVivSignGate(this IServiceCollection services)
        {
            // 与 Outbox / Skirk 共用同一惯例：时钟统一从注入的 TimeProvider 取
            services.TryAddSingleton(TimeProvider.System);

            // Scoped：与请求作用域一致；会话存储依赖于 Redis / 分布式锁
            services.AddScoped<ISignGateSessionStore, RedisSignGateSessionStore>();
            services.AddScoped<ISignGateTokenService, SignGateTokenService>();
            return services;
        }
    }
}
