using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Viv.Kinna.Extensions;
using Viv.Kinna.Options;
using Viv.Kinna.Ports;
using Viv.Kinna.SignalR;
using Viv.Kinna.WebSockets;

namespace Viv.Kinna.Hosting
{
    /// <summary>
    /// 程序集级自动装配：调用端只给一个装配类型（空标记类），框架扫描它所在程序集里的 Hub，
    /// 为每个 Hub 装配核心运行时、SignalR 与原生 WebSocket 两个传输、推送器，并把端口
    /// （身份解析 / 准入）的开放泛型按 Hub 闭合后统一替换。
    ///
    /// <para>新增 Hub 只写继承 <c>KinnaHubBase&lt;Self&gt;</c> 的类，不再逐个宿主手写
    /// <c>AddKinna&lt;THub&gt;()</c> / <c>AddKinnaSignalR&lt;THub&gt;()</c> /
    /// <c>AddKinnaWebSockets&lt;THub&gt;()</c> / <c>AddKinnaPusher&lt;THub&gt;()</c>；
    /// 端点统一由 <c>app.MapKinnaHubs()</c> 挂载。</para>
    /// </summary>
    public static class KinnaAssemblyHostingExtensions
    {
        private static readonly MethodInfo AddHubMethod = typeof(KinnaAssemblyHostingExtensions)
            .GetMethod(nameof(AddHub), BindingFlags.NonPublic | BindingFlags.Static)!;

        /// <summary>
        /// 扫描 <typeparamref name="TMarker"/> 所在程序集（以及 <see cref="KinnaAssemblyOptions.ExtraAssemblies"/>），
        /// 把其中继承 <c>KinnaHubBase&lt;Self&gt;</c> 的具体 Hub 全部装配。
        ///
        /// <para>每个 Hub 固定按 <c>AddKinna → AddKinnaSignalR → AddKinnaWebSockets → AddKinnaPusher</c>
        /// 的顺序注册（SignalR 在内层、原生 WebSocket 在最外层负责分流），调用端不需要知道这个顺序。</para>
        /// <para>端口按 <see cref="KinnaAssemblyOptions"/> 的开放泛型闭合后注册；没配准入且未显式允许默认值时，
        /// <see cref="KinnaAssemblyPortGuard"/> 会在启动期拒绝启动，而不是静默回落框架默认准入。</para>
        /// </summary>
        public static IServiceCollection AddKinnaFromAssembly<TMarker>(
            this IServiceCollection services,
            Action<KinnaAssemblyOptions>? configure = null)
            where TMarker : class
        {
            if (services.Any(descriptor => descriptor.ServiceType == typeof(KinnaAssemblyRegistration)))
            {
                throw new InvalidOperationException("[kinna] AddKinnaFromAssembly 只能调用一次");
            }

            var options = new KinnaAssemblyOptions();
            configure?.Invoke(options);
            ValidateOpenGeneric(nameof(KinnaAssemblyOptions.IdentityResolver), options.IdentityResolver);
            ValidateOpenGeneric(nameof(KinnaAssemblyOptions.Admission), options.Admission);

            var assemblies = new List<Assembly> { typeof(TMarker).Assembly };
            foreach (var extra in options.ExtraAssemblies)
            {
                if (extra is not null && !assemblies.Contains(extra))
                {
                    assemblies.Add(extra);
                }
            }

            var hubs = KinnaHubAssemblyScanner.FindHubs(assemblies);
            if (hubs.Count == 0)
            {
                throw new InvalidOperationException(
                    $"[kinna] 在 {string.Join("、", assemblies.Select(a => a.GetName().Name))} 里没有找到继承 KinnaHubBase<Self> 的 Hub 类型；" +
                    $"请确认装配类型 {typeof(TMarker).FullName} 与 Hub 在同一个程序集，或通过 ExtraAssemblies 补充");
            }

            foreach (var hubType in hubs)
            {
                try
                {
                    AddHubMethod.MakeGenericMethod(hubType).Invoke(null, [services, options]);
                }
                catch (TargetInvocationException ex) when (ex.InnerException is not null)
                {
                    ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                }
            }

            services.AddSingleton(new KinnaAssemblyRegistration(
                services,
                hubs,
                KinnaHubAssemblyScanner.FindUnsupportedHubs(assemblies, hubs),
                options.AllowDefaultAdmission));
            services.AddHostedService<KinnaAssemblyPortGuard>();

            return services;
        }

        private static void AddHub<THub>(IServiceCollection services, KinnaAssemblyOptions options)
            where THub : Hub
        {
            services.AddKinna<THub>(hubOptions => options.ConfigureHub?.Invoke(typeof(THub), hubOptions));
            services.AddKinnaSignalR<THub>();
            services.AddKinnaWebSockets<THub>();
            services.AddKinnaPusher<THub>([.. options.ExtraAssemblies]);

            if (options.IdentityResolver is not null)
            {
                var implementation = ClosePort(
                    options.IdentityResolver,
                    typeof(THub),
                    typeof(IKinnaIdentityResolver<>),
                    nameof(options.IdentityResolver));
                services.TryAddSingleton(typeof(IKinnaIdentityResolver<THub>), implementation);
            }

            if (options.Admission is not null)
            {
                var implementation = ClosePort(
                    options.Admission,
                    typeof(THub),
                    typeof(IKinnaAdmission<>),
                    nameof(options.Admission));
                services.Replace(ServiceDescriptor.Scoped(typeof(IKinnaAdmission<THub>), implementation));
            }
        }

        private static void ValidateOpenGeneric(string name, Type? type)
        {
            if (type is null)
            {
                return;
            }

            if (!type.IsGenericTypeDefinition || type.GetGenericArguments().Length != 1)
            {
                throw new InvalidOperationException(
                    $"[kinna] KinnaAssemblyOptions.{name} 必须是带一个类型参数的开放泛型定义（如 typeof(MyPort<>)），当前是 {type}");
            }
        }

        private static Type ClosePort(Type openType, Type hubType, Type portDefinition, string optionName)
        {
            Type closed;
            try
            {
                closed = openType.MakeGenericType(hubType);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException(
                    $"[kinna] KinnaAssemblyOptions.{optionName} = {openType} 无法闭合到 Hub {hubType.Name}：{ex.Message}", ex);
            }

            var portType = portDefinition.MakeGenericType(hubType);
            if (!portType.IsAssignableFrom(closed))
            {
                throw new InvalidOperationException(
                    $"[kinna] KinnaAssemblyOptions.{optionName} = {openType} 闭合到 Hub {hubType.Name} 后是 {closed}，" +
                    $"没有实现 {portType}");
            }

            return closed;
        }
    }
}
