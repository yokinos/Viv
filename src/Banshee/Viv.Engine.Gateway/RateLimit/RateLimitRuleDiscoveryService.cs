using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Viv.Engine.Gateway.Options;
using Viv.Engine.Hosting.Options;
using Viv.Engine.Hosting.RateLimit;
using Viv.Log;
using Yarp.ReverseProxy.Configuration;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 定期向各子服务拉取限流规则清单（<see cref="VivRateLimitManifest.EndpointPath"/>），
    /// 按来源集群的短名盖章（<c>Service = 短名</c>、<c>Name = {短名}-{规则名}</c>）后交给
    /// <see cref="RateLimitRuleSetProvider"/> 与本地 viv.ratelimit.json 合并。
    ///
    /// 目标地址与服务短名直接来自 YARP 的集群配置（<c>cluster-{短名}</c>），不额外维护一份服务清单。
    /// 规则只存在网关内存里：拉不到就沿用上次快照；连续失败超过阈值（默认 5 分钟）才丢弃该服务的规则，
    /// 避免“特性删了但旧规则一直生效”。请求热路径不碰这里。
    /// </summary>
    internal sealed class RateLimitRuleDiscoveryService : BackgroundService
    {
        private const string DiscoveryClientName = "viv-ratelimit-discovery";
        private const string ClusterIdPrefix = "cluster-";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

        private readonly IProxyConfigProvider _proxyConfig;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly RateLimitRuleSetProvider _ruleSetProvider;
        private readonly IServiceProvider _serviceProvider;
        private readonly TimeSpan _interval;
        private readonly TimeSpan _staleTimeout;

        private readonly Dictionary<string, ServiceState> _states = new(StringComparer.OrdinalIgnoreCase);

        public RateLimitRuleDiscoveryService(
            IProxyConfigProvider proxyConfig,
            IHttpClientFactory httpClientFactory,
            RateLimitRuleSetProvider ruleSetProvider,
            IOptions<VivGatewayOptions> gatewayOptions,
            IServiceProvider serviceProvider)
        {
            _proxyConfig = proxyConfig;
            _httpClientFactory = httpClientFactory;
            _ruleSetProvider = ruleSetProvider;
            _serviceProvider = serviceProvider;

            var options = gatewayOptions.Value;
            _interval = TimeSpan.FromSeconds(
                options.RateLimitDiscoveryIntervalSeconds > 0 ? options.RateLimitDiscoveryIntervalSeconds : 30);
            _staleTimeout = TimeSpan.FromSeconds(
                Math.Max(10, options.RateLimitDiscoveryStaleSeconds > 0 ? options.RateLimitDiscoveryStaleSeconds : 300));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PollOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log(logger => logger.Warning($"子服务限流规则发现轮询异常：{ex.Message}"));
                }

                try
                {
                    await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>跑一轮拉取（测试直接调用；生产由 <see cref="ExecuteAsync"/> 定时驱动）</summary>
        internal async Task PollOnceAsync(CancellationToken cancellationToken)
        {
            var clusters = _proxyConfig.GetConfig().Clusters;

            var results = await Task.WhenAll(clusters
                .Select(cluster => (ShortName: ResolveShortName(cluster.ClusterId), Cluster: cluster))
                .Where(x => x.ShortName != null)
                .Select(x => PollClusterAsync(x.ShortName!, x.Cluster, cancellationToken)))
                .ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow;
            var activeServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var changed = false;

            foreach (var result in results)
            {
                activeServices.Add(result.ShortName);
                changed |= ApplyResult(result, now);
            }

            // 已从路由配置里消失的服务：规则一并移除
            foreach (var service in _states.Keys.Where(k => !activeServices.Contains(k)).ToList())
            {
                _states.Remove(service);
                changed = true;
                Log(logger => logger.Info($"子服务已不在网关路由中，移除其限流规则：{service}"));
            }

            if (changed)
            {
                Publish();
            }
        }

        private async Task<ClusterPollResult> PollClusterAsync(string shortName, ClusterConfig cluster, CancellationToken cancellationToken)
        {
            var addresses = cluster.Destinations?.Values
                .Select(destination => destination.Address)
                .Where(address => !string.IsNullOrWhiteSpace(address))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [];

            if (addresses.Count == 0)
            {
                return new ClusterPollResult(shortName, null, "网关配置里该服务没有可用目标地址");
            }

            var fetches = await Task.WhenAll(addresses.Select(address => FetchAsync(address!, cancellationToken)))
                .ConfigureAwait(false);

            var manifests = fetches.Where(fetch => fetch.Manifest != null).Select(fetch => fetch.Manifest!).ToList();
            if (manifests.Count == 0)
            {
                var error = fetches.Select(fetch => fetch.Error).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e))
                    ?? "所有副本拉取失败";
                return new ClusterPollResult(shortName, null, error);
            }

            // 多副本（滚动发布时新旧版本并存）：取清单生成时刻最新的那一份
            var latest = manifests
                .OrderByDescending(manifest => manifest.GeneratedAtUnixMs)
                .ThenByDescending(manifest => manifest.Rules?.Count ?? 0)
                .First();

            return new ClusterPollResult(shortName, latest, null);
        }

        private async Task<(VivRateLimitManifest? Manifest, string? Error)> FetchAsync(string address, CancellationToken cancellationToken)
        {
            var url = address.TrimEnd('/') + VivRateLimitManifest.EndpointPath;
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var client = _httpClientFactory.CreateClient(DiscoveryClientName);
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    return (null, $"{url} 返回 {(int)response.StatusCode}");
                }

                var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                var manifest = JsonSerializer.Deserialize<VivRateLimitManifest>(json, VivRateLimitManifestJson.Options);
                return manifest == null ? (null, $"{url} 返回空清单") : (manifest, null);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, $"{url} 请求超时");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return (null, $"{url} 拉取失败：{ex.Message}");
            }
        }

        private bool ApplyResult(ClusterPollResult result, DateTimeOffset now)
        {
            _states.TryGetValue(result.ShortName, out var state);

            if (result.Manifest is { } manifest)
            {
                var rules = NamespaceRules(result.ShortName, manifest.Rules);
                var signature = JsonSerializer.Serialize(rules, VivRateLimitManifestJson.Options);

                var changed = false;
                var isNew = state == null;
                if (isNew)
                {
                    state = new ServiceState();
                    _states[result.ShortName] = state;
                }

                if (!string.Equals(state!.Signature, signature, StringComparison.Ordinal))
                {
                    var wasEmpty = state.Rules.Count == 0;
                    state.Rules = rules;
                    state.Signature = signature;
                    changed = true;
                    Log(logger => logger.Info(
                        $"{(wasEmpty ? "加载" : "更新")}子服务限流规则：{result.ShortName} 共 {rules.Count} 条"));
                }

                if (!isNew && state.Failing)
                {
                    state.Failing = false;
                    Log(logger => logger.Info($"子服务限流规则拉取已恢复：{result.ShortName}"));
                }

                state.LastSuccess = now;
                return changed;
            }

            // 拉取失败：沿用上次快照，超过 stale 阈值才丢弃
            if (state == null)
            {
                state = new ServiceState { Failing = true };
                _states[result.ShortName] = state;
                Log(logger => logger.Warning(
                    $"子服务限流规则拉取失败：{result.ShortName}（{result.Error}）。该服务目前只受默认规则限制"));
                return false;
            }

            if (!state.Failing)
            {
                state.Failing = true;
                Log(logger => logger.Warning(
                    $"子服务限流规则拉取失败：{result.ShortName}（{result.Error}），沿用上次拉到的规则"));
            }

            if (state.Rules.Count > 0 && now - state.LastSuccess > _staleTimeout)
            {
                var removed = state.Rules.Count;
                state.Rules = [];
                state.Signature = string.Empty;
                Log(logger => logger.Warning(
                    $"子服务限流规则超过 {(int)_staleTimeout.TotalSeconds} 秒未成功拉取：{result.ShortName}，已移除其 {removed} 条规则"));
                return true;
            }

            return false;
        }

        private void Publish()
        {
            var rules = _states
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .SelectMany(kv => kv.Value.Rules)
                .ToList();

            _ruleSetProvider.UpdateDiscovered(rules);
        }

        /// <summary>
        /// 清单里的规则名只在服务内唯一，这里拼上短名做命名空间（<c>herta-chat-send-1</c>），
        /// 同时盖章 <c>Service = 短名</c>，让中间件按服务短名匹配。
        /// </summary>
        private static List<VivRateLimitRule> NamespaceRules(string shortName, IReadOnlyList<VivRateLimitRule>? rawRules)
        {
            var result = new List<VivRateLimitRule>();
            if (rawRules == null)
            {
                return result;
            }

            foreach (var raw in rawRules)
            {
                if (raw == null || string.IsNullOrWhiteSpace(raw.Name))
                {
                    continue;
                }

                result.Add(new VivRateLimitRule
                {
                    Name = $"{shortName}-{raw.Name.Trim().ToLowerInvariant()}",
                    Service = shortName,
                    Path = raw.Path,
                    Methods = raw.Methods?.ToList(),
                    Dimension = raw.Dimension,
                    CustomDimension = raw.CustomDimension,
                    PermitLimit = raw.PermitLimit,
                    Window = raw.Window,
                    QueueLimit = raw.QueueLimit
                });
            }

            return result;
        }

        private static string? ResolveShortName(string? clusterId)
        {
            if (string.IsNullOrWhiteSpace(clusterId) || !clusterId.StartsWith(ClusterIdPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var shortName = clusterId[ClusterIdPrefix.Length..].Trim().ToLowerInvariant();
            return shortName.Length == 0 ? null : shortName;
        }

        private void Log(Action<ILoggerContract> write)
        {
            if (_serviceProvider.GetService(typeof(ILoggerContract)) is ILoggerContract logger)
            {
                write(logger);
            }
        }

        private sealed class ServiceState
        {
            public List<VivRateLimitRule> Rules { get; set; } = [];

            public string Signature { get; set; } = string.Empty;

            public DateTimeOffset LastSuccess { get; set; } = DateTimeOffset.MinValue;

            public bool Failing { get; set; }
        }

        private readonly record struct ClusterPollResult(string ShortName, VivRateLimitManifest? Manifest, string? Error);
    }
}
