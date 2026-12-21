using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Viv.Kinna.Options;
using Viv.Log;

namespace Viv.Kinna.Connections
{
    /// <summary>标记「这个 Hub 类型调用过 <c>AddKinna&lt;THub&gt;()</c>」，供 <see cref="KinnaHubRegistry"/> 收集。</summary>
    internal sealed class KinnaHubMarker
    {
        public KinnaHubMarker(Type hubType) => HubType = hubType;

        public Type HubType { get; }
    }

    /// <summary>
    /// 本进程注册过的 Hub 清单。启动校验用：判断 <c>VivOptions:KinnaOption</c> 数组里的 HubName
    /// 是否拼错/重复，以及各 Hub 最终生效的 HubPath / Prefix 是否冲突。
    /// </summary>
    internal sealed class KinnaHubRegistry
    {
        public KinnaHubRegistry(IEnumerable<KinnaHubMarker> markers)
        {
            HubTypes = markers.Select(m => m.HubType).Distinct().ToList();
        }

        public IReadOnlyList<Type> HubTypes { get; }
    }

    /// <summary>
    /// 启动期校验多 Hub 配置。目标是把以前「任意键被 Binder 静默忽略、直到端点冲突或串组才发现」的问题
    /// 提前到启动时暴露：
    /// <list type="bullet">
    /// <item>KinnaOption 数组条目缺 HubName / HubName 重复 → 抛错（无法确定对应关系）；</item>
    /// <item>HubName 没有对应的 AddKinna → 告警（该段配置不会生效，通常是类名拼错）；</item>
    /// <item>多个启用 SignalR 的 Hub 最终 HubPath 相同 → 抛错（端点会冲突）；</item>
    /// <item>多个 Hub 最终 Prefix 相同 → 抛错（用户 Key / 群名会串）；</item>
    /// <item>多个启用项对进程级 EnableDetailedErrors 配了不同值 → 抛错（AddSignalR 只配一次）。</item>
    /// </list>
    /// </summary>
    internal sealed class KinnaHubConfigValidator : IHostedService
    {
        private const string KinnaSection = "VivOptions:KinnaOption";
        private const string HubsSection = "Hubs";

        private readonly KinnaHubRegistry _registry;
        private readonly IServiceProvider _provider;
        private readonly IConfiguration? _configuration;
        private readonly ILoggerContract? _logger;

        public KinnaHubConfigValidator(
            KinnaHubRegistry registry,
            IServiceProvider provider,
            IConfiguration? configuration = null,
            ILoggerContract? logger = null)
        {
            _registry = registry;
            _provider = provider;
            _configuration = configuration;
            _logger = logger;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Validate();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        internal void Validate()
        {
            var entries = _configuration?
                .GetSection(KinnaSection)
                .GetSection(HubsSection)
                .GetChildren()
                .ToList() ?? [];

            var registered = new HashSet<string>(
                _registry.HubTypes.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                var name = entry["HubName"];
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new InvalidOperationException(
                        $"[kinna] {KinnaSection}:{HubsSection}:{entry.Key} 缺少 HubName，无法对应到具体 Hub");
                }

                name = name.Trim();
                if (!seen.Add(name))
                {
                    throw new InvalidOperationException(
                        $"[kinna] {KinnaSection}:{HubsSection} 数组里配置了重复的 HubName：{name}");
                }

                if (!registered.Contains(name))
                {
                    var known = string.Join("、", registered.OrderBy(n => n, StringComparer.Ordinal));
                    _logger?.Warning(
                        $"[kinna] {KinnaSection}:{HubsSection} 数组里的 HubName「{name}」没有对应的 AddKinna<{name}>()，" +
                        $"该项配置不会生效（已注册：{known}）");
                }
            }

            // 看最终生效值（配置项 + 代码回调之后）而不是配置原文：
            // 代码里 configure 回调也可能把两个 Hub 改成同一个路径
            var resolved = new List<(string Hub, KinnaOptions Options)>(_registry.HubTypes.Count);
            foreach (var hubType in _registry.HubTypes)
            {
                var sessionType = typeof(IKinnaSession<>).MakeGenericType(hubType);
                // 用非泛型基接口取 Options：Options 声明在 IKinnaSession 上，不在 IKinnaSession<THub> 上
                if (_provider.GetService(sessionType) is not IKinnaSession session)
                {
                    continue;
                }

                resolved.Add((hubType.Name, session.Options));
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

            var prefixConflict = resolved
                .GroupBy(x => x.Options.Prefix ?? string.Empty, StringComparer.Ordinal)
                .FirstOrDefault(g => g.Count() > 1);
            if (prefixConflict is not null)
            {
                throw new InvalidOperationException(
                    $"[kinna] 多个 Hub 使用了相同的 Prefix「{prefixConflict.Key}」：" +
                    $"{string.Join("、", prefixConflict.Select(x => x.Hub))}。" +
                    $"用户 Key / 群名会串，请在 {KinnaSection}:{HubsSection} 数组里为各 Hub 配不同的 Prefix");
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
