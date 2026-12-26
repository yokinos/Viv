using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Viv.Kinna.Connections;
using Viv.Kinna.Options;
using Viv.Log;

namespace Viv.Kinna.SignalR
{
    /// <summary>
    /// SignalR 传输的接入点：注册 SignalR 发送器与 Hub 端点映射。
    /// 核心（<c>AddKinna&lt;THub&gt;()</c>）只装配传输无关的运行时，不再引用 SignalR；
    /// 宿主需要 SignalR 时显式调用 <see cref="AddKinnaSignalR{THub}"/> 并在管道里
    /// <see cref="MapKinnaHub{THub}"/>。
    ///
    /// <para>多传输时的注册顺序：先 <c>AddKinnaSignalR</c>，后 <c>AddKinnaWebSockets</c> ——
    /// 原生 WebSocket 是最外层，按连接归属分流，其余目标转给内层 SignalR。</para>
    /// </summary>
    public static class KinnaSignalRServiceCollectionExtensions
    {
        private const string KinnaSection = "VivOptions:KinnaOption";

        /// <summary>
        /// 为 <typeparamref name="THub"/> 接入 SignalR 传输：注册 SignalR 服务、进程级 Hub 选项、
        /// 发送器与启动校验。不调用这里就没有 SignalR 端点，也不会解析 IHubContext。
        /// </summary>
        public static IServiceCollection AddKinnaSignalR<THub>(this IServiceCollection services) where THub : Hub
        {
            services.AddSignalR();

            // EnableDetailedErrors 是进程级选项（AddSignalR 只配一次）。配置在运行时才绑定，
            // 注册期读不到，所以挂到 HubOptions 的 Configure 里延迟取；多个 Hub 配了不同值
            // 由 KinnaSignalRConfigValidator 在启动期报错
            services.AddOptions<HubOptions>().Configure<IServiceProvider>((options, provider) =>
            {
                options.EnableDetailedErrors = ResolveDetailedErrors(provider);
            });

            // 多 Hub 配置的 SignalR 专属校验：HubPath 冲突、EnableDetailedErrors 一致性
            services.AddSingleton(new KinnaSignalRHubMarker(typeof(THub)));
            services.TryAddSingleton<KinnaSignalRHubRegistry>();
            services.AddHostedService<KinnaSignalRConfigValidator>();

            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IKinnaTransport<THub>, SignalRKinnaTransport<THub>>());

            // 核心的 MapKinnaHubs() 通过映射器遍历已注册 Hub，统一挂 SignalR 端点
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IKinnaEndpointMapper, SignalRKinnaEndpointMapper>());

            return services;
        }

        /// <summary>
        /// 按本 Hub 的 HubPath 映射 SignalR 端点。
        ///
        /// <see cref="KinnaOptions.EnableSignalR"/> 为 false 时直接返回：这样即使宿主没删掉
        /// 这行调用，也不会把 <c>/hubs/*</c> 暴露出去。配置说话，不靠调用方记得清理。
        /// </summary>
        public static WebApplication MapKinnaHub<THub>(this WebApplication app, string? pattern = null)
            where THub : Hub
        {
            var session = app.Services.GetRequiredService<IKinnaSession<THub>>();

            if (!session.Options.EnableSignalR)
            {
                return app;
            }

            // 新加 Hub 时最容易漏的一步：不继承基类也能编译、也能握手成功，
            // 但连接不会进连接表 —— 推送找不到人、顶号踢不到、租约也扫不到。
            // 全程不报错，只是消息发不出去，排查成本很高，所以在启动时喊一声
            if (!typeof(KinnaHubBase<THub>).IsAssignableFrom(typeof(THub)))
            {
                app.Services.GetService<ILoggerContract>()?.Warning(
                    $"[kinna:{session.Hub}] {typeof(THub).FullName} 没有继承 KinnaHubBase<{typeof(THub).Name}>，"
                    + "它的连接不会被登记，下行推送和租约清扫都找不到它。");
            }

            app.MapHub<THub>(pattern ?? session.Options.HubPath);
            return app;
        }

        internal static bool ResolveDetailedErrors(IServiceProvider provider)
        {
            var module = provider.GetService<KinnaModuleOptions>()
                ?? provider.GetService<IConfiguration>()
                    ?.GetSection(KinnaSection)
                    .Get<KinnaModuleOptions>();

            return module?.Hubs?.FirstOrDefault()?.EnableDetailedErrors ?? false;
        }
    }
}
