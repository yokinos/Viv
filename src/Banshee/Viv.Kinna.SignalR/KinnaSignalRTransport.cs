using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Viv.Kinna.Connections;
using Viv.Kinna.Options;

namespace Viv.Kinna.SignalR
{
    /// <summary>
    /// SignalR 传输的发送器接入口：<see cref="KinnaOptions.EnableSignalR"/> 关掉时原样返回内层，
    /// 不去解析 <c>IHubContext&lt;THub&gt;</c>（只跑原生 WebSocket 的宿主不必为它准备任何东西）。
    /// </summary>
    internal sealed class SignalRKinnaTransport<THub> : IKinnaTransport<THub> where THub : Hub
    {
        public IKinnaClientSender CreateSender(IServiceProvider services, KinnaOptions options, IKinnaClientSender inner)
        {
            if (!options.EnableSignalR)
            {
                return inner;
            }

            return new KinnaClientSender<THub>(services.GetRequiredService<IHubContext<THub>>());
        }
    }

    /// <summary>标记「这个 Hub 调用过 AddKinnaSignalR&lt;THub&gt;()」，供启动校验收集。</summary>
    internal sealed class KinnaSignalRHubMarker
    {
        public KinnaSignalRHubMarker(Type hubType) => HubType = hubType;

        public Type HubType { get; }
    }

    /// <summary>本进程接入过 SignalR 传输的 Hub 清单。</summary>
    internal sealed class KinnaSignalRHubRegistry
    {
        public KinnaSignalRHubRegistry(IEnumerable<KinnaSignalRHubMarker> markers)
        {
            HubTypes = markers.Select(m => m.HubType).Distinct().ToList();
        }

        public IReadOnlyList<Type> HubTypes { get; }
    }

    /// <summary>
    /// SignalR 专属的多 Hub 启动校验（从核心的 KinnaHubConfigValidator 拆出来）：
    /// <list type="bullet">
    /// <item>多个启用 SignalR 的 Hub 最终 HubPath 相同 → 抛错（端点会冲突）；</item>
    /// <item>多个 Hub 对进程级 EnableDetailedErrors 配了不同值 → 抛错（AddSignalR 只配一次）。</item>
    /// </list>
    /// 传输无关的校验（HubName 拼错/重复、Prefix 冲突）仍在核心的 KinnaHubConfigValidator 里。
    /// </summary>
    internal sealed class KinnaSignalRConfigValidator : IHostedService
    {
        private const string KinnaSection = "VivOptions:KinnaOption";
        private const string HubsSection = "Hubs";

        private readonly KinnaSignalRHubRegistry _registry;
        private readonly IServiceProvider _provider;

        public KinnaSignalRConfigValidator(KinnaSignalRHubRegistry registry, IServiceProvider provider)
        {
            _registry = registry;
            _provider = provider;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Validate();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        internal void Validate()
        {
            var resolved = new List<(string Hub, KinnaOptions Options)>(_registry.HubTypes.Count);
            foreach (var hubType in _registry.HubTypes)
            {
                var optionsType = typeof(IKinnaHubOptions<>).MakeGenericType(hubType);
                if (_provider.GetService(optionsType) is IKinnaHubOptions hubOptions)
                {
                    resolved.Add((hubType.Name, hubOptions.Options));
                }
            }

            var pathConflict = resolved
                .Where(x => x.Options.EnableSignalR)
                .GroupBy(x => (x.Options.HubPath ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1);
            if (pathConflict is not null)
            {
                throw new InvalidOperationException(
                    $"[kinna] 多个启用 SignalR 的 Hub 使用了相同的 HubPath「{pathConflict.Key}」：" +
                    $"{string.Join("、", pathConflict.Select(x => x.Hub))}。" +
                    $"请在 {KinnaSection}:{HubsSection} 数组里为各 Hub 配不同的 HubPath");
            }

            // EnableDetailedErrors 是 SignalR 进程级选项（AddSignalR 只配一次）：多 Hub 配了不同值直接报错
            var detailedErrors = resolved
                .Select(x => x.Options.EnableDetailedErrors)
                .Distinct()
                .ToList();
            if (detailedErrors.Count > 1)
            {
                throw new InvalidOperationException(
                    "[kinna] EnableDetailedErrors 是进程级配置，多个 Hub 只能有一个值：" +
                    $"{string.Join("、", resolved.Select(x => $"{x.Hub}={x.Options.EnableDetailedErrors}"))}");
            }
        }
    }
}
