using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Viv.Log;
using Viv.Engine.Gateway.Options;
using Viv.Engine.Hosting.Options;
using Viv.Contracts.Abstractions.Models;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 固定窗口限流中间件，计数放在 Redis（<see cref="IRateLimitCounter"/>），
    /// 所以多个网关副本共用一份配额。
    ///
    /// 规则来自 <c>viv.ratelimit.json</c>（<see cref="VivRateLimitOptions"/>）：
    /// <see cref="VivRateLimitOptions.DefaultRule"/> 对所有请求生效，<see cref="VivRateLimitOptions.Rules"/>
    /// 按 服务短名 / 下游路径 / 方法 匹配；一次请求命中多条就各记各的，任一条超限即 429。
    ///
    /// 同一个中间件挂两次（<see cref="RateLimitStage"/>）：
    /// 认证前只跑 <c>ip</c> / <c>global</c> 规则（挡洪峰，不花 JWT 验签）；认证后跑
    /// <c>user</c> / <c>appId</c> / <c>tenant</c> 规则（值取自已验签的 claims）。
    ///
    /// 用它替掉 <c>UseRateLimiter()</c> + <c>AddFixedWindowLimiter</c>：框架那套的分区工厂是同步签名
    /// （<c>Func&lt;TKey, RateLimitLease&gt;</c>），拿不到 Redis 的异步结果，只能在请求线程上阻塞等待，
    /// 在网关这种高并发入口是明摆着的线程池风险。
    ///
    /// 降级是分层的，不是全放或全拦：
    /// <list type="bullet">
    /// <item>有 Redis、Redis 正常 → 全副本共享计数</item>
    /// <item>没配 Redis，或 Redis 这一刻不可用 → 退回本机分区计数（每副本各一份，按规则自己的阈值）</item>
    /// <item>规则的 PermitLimit &lt;= 0 → 该规则完全不限流（配置语义，不是降级）</item>
    /// </list>
    /// 降级时不会放行全部请求：那等于「Redis 一抖，防刷就没了」，比多放几倍请求更糟。
    /// </summary>
    internal sealed class DistributedRateLimitMiddleware
    {
        /// <summary>键前缀。带上窗口时间片，所以不同窗口是不同的键，过期即淘汰</summary>
        private const string KeyPrefix = "viv:rl:";

        /// <summary>降级告警只打一次：Redis 挂掉期间每个请求都打一行会把日志淹掉</summary>
        private static int _degradedWarned;

        /// <summary>自定义维度取值器抛异常只告警一次（按维度名去重）</summary>
        private static readonly ConcurrentDictionary<string, byte> _customDimensionWarned = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>自定义放行判定失败只告警一次（按判定名去重）</summary>
        private static readonly ConcurrentDictionary<string, byte> _gateWarned = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>本机兜底分区键的分隔符（单元分隔符，正常维度值不会出现）</summary>
        private const char FallbackSeparator = '\u001F';

        private readonly RequestDelegate _next;
        private readonly RateLimitRuleSetProvider _rules;
        private readonly IRateLimitCounter _counter;
        private readonly IServiceProvider _serviceProvider;
        private readonly RateLimitStage _stage;
        private readonly IReadOnlyList<IVivRateLimitGate> _gates;
        private readonly TimeSpan _gateTimeout;

        /// <summary>
        /// 本机兜底限流器。分区键里带规则名 + 维度 + 值 + 阈值参数：
        /// 配置改了阈值（编译出新的规则对象，分区键里的参数跟着变）自然落到新分区，
        /// 不需要重启，也不会和旧阈值的计数混在一起。
        /// </summary>
        private readonly PartitionedRateLimiter<string> _fallback;

        public DistributedRateLimitMiddleware(
            RequestDelegate next,
            RateLimitRuleSetProvider rules,
            IRateLimitCounter counter,
            IServiceProvider serviceProvider,
            RateLimitStage stage,
            IEnumerable<IVivRateLimitGate>? gates = null,
            IOptions<VivGatewayOptions>? gatewayOptions = null)
        {
            _next = next;
            _rules = rules;
            _counter = counter;
            _serviceProvider = serviceProvider;
            _stage = stage;
            _gates = gates?.Where(gate => gate != null).ToList() ?? [];

            var gateTimeoutMs = gatewayOptions?.Value.RateLimitGateTimeoutMilliseconds ?? 0;
            _gateTimeout = TimeSpan.FromMilliseconds(gateTimeoutMs > 0 ? gateTimeoutMs : 1000);

            _fallback = PartitionedRateLimiter.Create<string, string>(partitionKey =>
            {
                var parts = partitionKey.Split(FallbackSeparator, 6);
                var permitLimit = int.Parse(parts[3], CultureInfo.InvariantCulture);
                var windowSeconds = int.Parse(parts[4], CultureInfo.InvariantCulture);
                var queueLimit = int.Parse(parts[5], CultureInfo.InvariantCulture);

                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = Math.Max(0, queueLimit)
                });
            });
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var ruleSet = _rules.Current;
            var target = RateLimitTargetResolver.Resolve(context);
            var matched = ruleSet.Match(_stage, in target);

            var checks = new List<PendingRule>(matched.Count);
            foreach (var rule in matched)
            {
                // 约定：PermitLimit <= 0 表示该规则不限流
                if (rule.PermitLimit <= 0)
                {
                    continue;
                }

                var value = ResolveDimensionValue(rule, context);
                if (string.IsNullOrEmpty(value))
                {
                    // 身份类维度拿不到值（匿名请求、缺 claim）→ 跳过这条规则，不是拒绝
                    continue;
                }

                // 白名单按维度豁免：命中只跳过这条规则，不计入次数、不写 Redis 键、不占本机配额
                if (ruleSet.IsWhitelisted(rule.Dimension, value))
                {
                    continue;
                }

                checks.Add(CreateCheck(rule, value));
            }

            var leases = new List<IDisposable>();

            if (checks.Count > 0)
            {
                // 各规则并行计数：命中多条规则时只等最慢的那一次往返
                var counts = await Task.WhenAll(checks.Select(check =>
                    _counter.TryIncrementAsync(check.Key, check.Ttl, context.RequestAborted))).ConfigureAwait(false);

                var degraded = false;
                TimeSpan? retryAfter = null;

                for (var i = 0; i < checks.Count; i++)
                {
                    var check = checks[i];

                    if (counts[i] is { } count)
                    {
                        // 超限的请求也已经记了数：防刷场景下「被拒的尝试」本来就该占配额
                        if (count > check.Rule.PermitLimit)
                        {
                            KeepLongerWindow(ref retryAfter, check.Window);
                        }

                        continue;
                    }

                    // 计数器不可用 → 这条规则退回本机分区限流
                    degraded = true;
                    var lease = await _fallback.AcquireAsync(check.FallbackPartition, permitCount: 1, context.RequestAborted)
                        .ConfigureAwait(false);

                    if (lease.IsAcquired)
                    {
                        leases.Add(lease);
                    }
                    else
                    {
                        lease.Dispose();
                        KeepLongerWindow(ref retryAfter, check.Window);
                    }
                }

                if (degraded)
                {
                    WarnDegradedOnce();
                }

                if (retryAfter is { } retry)
                {
                    foreach (var lease in leases)
                    {
                        lease.Dispose();
                    }

                    await RejectAsync(context, retry).ConfigureAwait(false);
                    return;
                }
            }

            try
            {
                // 自定义放行判定（只做否决）：认证后、内置规则全通过之后跑，前面挡掉的不浪费自定义判定
                if (_stage == RateLimitStage.PostAuth && _gates.Count > 0)
                {
                    var gateRetryAfter = await RunGatesAsync(context).ConfigureAwait(false);
                    if (gateRetryAfter is { } gateRetry)
                    {
                        await RejectAsync(context, gateRetry).ConfigureAwait(false);
                        return;
                    }
                }

                await _next(context).ConfigureAwait(false);
            }
            finally
            {
                foreach (var lease in leases)
                {
                    lease.Dispose();
                }
            }
        }

        private async Task<TimeSpan?> RunGatesAsync(HttpContext context)
        {
            foreach (var gate in _gates)
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
                timeoutCts.CancelAfter(_gateTimeout);

                try
                {
                    var verdict = await gate.CheckAsync(context, timeoutCts.Token).ConfigureAwait(false);
                    if (!verdict.Allowed)
                    {
                        return TimeSpan.FromSeconds(Math.Max(1, verdict.RetryAfterSeconds));
                    }
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    WarnGateFailedOnce(gate, $"超时（超过 {(int)_gateTimeout.TotalMilliseconds}ms）");
                }
                catch (Exception ex)
                {
                    // 插件自己炸了不该把请求变成 500：按放行处理并告警
                    WarnGateFailedOnce(gate, ex.Message);
                }
            }

            return null;
        }

        private void WarnGateFailedOnce(IVivRateLimitGate gate, string reason)
        {
            string name;
            try
            {
                name = string.IsNullOrWhiteSpace(gate.Name) ? gate.GetType().Name : gate.Name;
            }
            catch (Exception)
            {
                name = gate.GetType().Name;
            }

            if (!_gateWarned.TryAdd(name, 0))
            {
                return;
            }

            if (_serviceProvider.GetService(typeof(ILoggerContract)) is ILoggerContract logger)
            {
                logger.Warning($"自定义限流判定 '{name}' 执行失败，本次按放行处理，后续同类失败不再重复告警：{reason}");
            }
        }

        private static PendingRule CreateCheck(CompiledRateLimitRule rule, string value)
        {
            var window = TimeSpan.FromSeconds(rule.Window);
            var windowIndex = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / (long)rule.Window;
            var dimension = rule.Dimension.ToString().ToLowerInvariant();

            var key = string.Create(CultureInfo.InvariantCulture,
                $"{KeyPrefix}{rule.Name}:{dimension}:{value}:{windowIndex}");

            var fallbackPartition = string.Join(FallbackSeparator,
                rule.Name,
                dimension,
                value,
                rule.PermitLimit.ToString(CultureInfo.InvariantCulture),
                rule.Window.ToString(CultureInfo.InvariantCulture),
                rule.QueueLimit.ToString(CultureInfo.InvariantCulture));

            return new PendingRule(rule, key, window * 2, fallbackPartition, window);
        }

        private string? ResolveDimensionValue(CompiledRateLimitRule rule, HttpContext context)
        {
            if (rule.Dimension == VivRateLimitDimension.Custom)
            {
                var provider = _rules.FindCustomDimension(rule.CustomDimension);
                if (provider == null)
                {
                    return null;
                }

                try
                {
                    var customValue = provider.ResolveDimensionValue(context);
                    return string.IsNullOrWhiteSpace(customValue) ? null : customValue;
                }
                catch (Exception ex)
                {
                    // 插件自己炸了不该把请求变成 500：按「取不到值」跳过这条规则并告警
                    WarnCustomDimensionFailedOnce(rule, ex);
                    return null;
                }
            }

            return rule.Dimension switch
            {
                VivRateLimitDimension.Global => "all",
                // UseForwardedHeaders 已把 RemoteIpAddress 换成真实客户端 IP
                VivRateLimitDimension.Ip => context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                VivRateLimitDimension.User => GetClaim(context, ClaimTypes.NameIdentifier)
                    ?? GetClaim(context, JwtRegisteredClaimNames.Sub),
                VivRateLimitDimension.AppId => GetClaim(context, VivClaimTypes.AppId),
                VivRateLimitDimension.Tenant => GetClaim(context, VivClaimTypes.SubjectId),
                _ => null
            };
        }

        private void WarnCustomDimensionFailedOnce(CompiledRateLimitRule rule, Exception ex)
        {
            var dimension = rule.CustomDimension ?? string.Empty;
            if (!_customDimensionWarned.TryAdd(dimension, 0))
            {
                return;
            }

            if (_serviceProvider.GetService(typeof(ILoggerContract)) is ILoggerContract logger)
            {
                logger.Warning(
                    $"自定义限流维度 '{dimension}' 取值失败（规则 {rule.Name}），本次跳过该规则，后续同类失败不再重复告警：{ex.Message}");
            }
        }

        private static string? GetClaim(HttpContext context, string claimType)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var value = context.User.FindFirst(claimType)?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static void KeepLongerWindow(ref TimeSpan? current, TimeSpan candidate)
        {
            if (current is null || candidate > current.Value)
            {
                current = candidate;
            }
        }

        private static Task RejectAsync(HttpContext context, TimeSpan retryAfter)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;

            // 命中多条规则时取最长窗口：客户端等到所有规则都重置再重试才是安全的
            context.Response.Headers.RetryAfter =
                Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

            return Task.CompletedTask;
        }

        private void WarnDegradedOnce()
        {
            if (Interlocked.Exchange(ref _degradedWarned, 1) == 1)
            {
                return;
            }

            if (_serviceProvider.GetService(typeof(ILoggerContract)) is ILoggerContract logger)
            {
                logger.Warning(
                    "限流计数器不可用（未配置 Redis 或 Redis 暂时连不上），已退回本机分区限流：" +
                    "每个网关副本各算一份配额，实际阈值会随副本数放大");
            }
        }

        /// <summary>一条待计数的规则检查项</summary>
        private readonly record struct PendingRule(
            CompiledRateLimitRule Rule,
            string Key,
            TimeSpan Ttl,
            string FallbackPartition,
            TimeSpan Window);
    }
}
