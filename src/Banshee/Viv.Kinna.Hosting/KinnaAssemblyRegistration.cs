using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Viv.Kinna.Ports;
using Viv.Log;

namespace Viv.Kinna.Hosting
{
    /// <summary>
    /// <c>AddKinnaFromAssembly</c> 登记时的快照：扫到的 Hub 清单、没被装配的 Hub 清单、允许的准入策略，
    /// 以及注册完成时的服务描述符集合（只读不实例化）。
    /// </summary>
    internal sealed class KinnaAssemblyRegistration
    {
        public KinnaAssemblyRegistration(
            IServiceCollection services,
            IReadOnlyList<Type> hubTypes,
            IReadOnlyList<Type> unsupportedHubTypes,
            bool allowDefaultAdmission)
        {
            Services = services;
            HubTypes = hubTypes;
            UnsupportedHubTypes = unsupportedHubTypes;
            AllowDefaultAdmission = allowDefaultAdmission;
        }

        public IServiceCollection Services { get; }

        public IReadOnlyList<Type> HubTypes { get; }

        public IReadOnlyList<Type> UnsupportedHubTypes { get; }

        public bool AllowDefaultAdmission { get; }
    }

    /// <summary>
    /// 自动装配后的启动守卫：
    /// <list type="bullet">
    /// <item>扫到的程序集里有继承 Hub 但没继承 <c>KinnaHubBase&lt;Self&gt;</c> 的具体类 → 告警（不会被自动装配）；</item>
    /// <item>每个扫到的 Hub 必须已注册 <c>IKinnaIdentityResolver&lt;THub&gt;</c>，否则拒绝启动；</item>
    /// <item>未设 <c>AllowDefaultAdmission</c> 时，准入不能仍是核心默认的 <c>KinnaIdentityAdmission&lt;&gt;</c>，
    /// 否则拒绝启动 —— 新加 Hub 漏配业务准入时不会静默放行。</item>
    /// </list>
    /// 只检查描述符，不实例化端口，避免业务侧依赖尚未装配完成时误报。
    /// </summary>
    internal sealed class KinnaAssemblyPortGuard : IHostedService
    {
        private readonly KinnaAssemblyRegistration _registration;
        private readonly ILoggerContract? _logger;

        public KinnaAssemblyPortGuard(KinnaAssemblyRegistration registration, ILoggerContract? logger = null)
        {
            _registration = registration;
            _logger = logger;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            foreach (var type in _registration.UnsupportedHubTypes)
            {
                _logger?.Warning(
                    $"[kinna] {type.FullName} 继承 Hub 但没有声明 KinnaHubBase<{type.Name}>，" +
                    "不会被 AddKinnaFromAssembly 自动装配；若它是普通 SignalR Hub 可忽略");
            }

            foreach (var hubType in _registration.HubTypes)
            {
                var resolverService = typeof(IKinnaIdentityResolver<>).MakeGenericType(hubType);
                if (!_registration.Services.Any(descriptor => descriptor.ServiceType == resolverService))
                {
                    throw new InvalidOperationException(
                        $"[kinna] Hub {hubType.Name} 缺少 IKinnaIdentityResolver<{hubType.Name}> 注册；" +
                        "请在 AddKinnaFromAssembly 的 IdentityResolver 里指定开放泛型实现，拒绝启动");
                }

                if (_registration.AllowDefaultAdmission)
                {
                    continue;
                }

                var admissionService = typeof(IKinnaAdmission<>).MakeGenericType(hubType);
                var descriptor = _registration.Services.LastOrDefault(d => d.ServiceType == admissionService);
                if (descriptor is null)
                {
                    throw new InvalidOperationException(
                        $"[kinna] Hub {hubType.Name} 缺少 IKinnaAdmission<{hubType.Name}> 注册，拒绝启动");
                }

                if (descriptor.ImplementationType is { IsGenericType: true } implementation
                    && implementation.GetGenericTypeDefinition() == typeof(KinnaIdentityAdmission<>))
                {
                    throw new InvalidOperationException(
                        $"[kinna] Hub {hubType.Name} 的 IKinnaAdmission 仍是框架默认的 KinnaIdentityAdmission（只校验身份完整性）；" +
                        "请在 AddKinnaFromAssembly 的 Admission 里指定开放泛型实现，或显式替换；" +
                        "确实要用默认值请设置 AllowDefaultAdmission = true，拒绝启动");
                }
            }

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
