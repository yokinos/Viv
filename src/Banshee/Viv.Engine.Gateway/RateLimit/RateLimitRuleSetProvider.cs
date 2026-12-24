using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Options;
using Viv.Engine.Hosting.Options;
using Viv.Log;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 把 <see cref="VivRateLimitOptions"/> 的当前快照 + 网关从子服务拉到的规则清单
    /// 编译成 <see cref="RateLimitRuleSet"/>。
    ///
    /// 两个来源任一变化（配置热重载换实例 / <see cref="UpdateDiscovered"/> 传了新快照）就重新编译。
    /// 认证前 / 认证后两个中间件实例共用这一个单例：配置只编译一次，
    /// 规则写错时的告警也只打一遍（而不是每个阶段各刷一条）。
    /// </summary>
    internal sealed class RateLimitRuleSetProvider
    {
        private readonly IOptionsMonitor<VivRateLimitOptions> _options;
        private readonly IServiceProvider _serviceProvider;
        private readonly Dictionary<string, IVivRateLimitDimensionProvider> _customDimensions;

        private sealed record Snapshot(
            VivRateLimitOptions Options,
            IReadOnlyList<VivRateLimitRule> Discovered,
            RateLimitRuleSet RuleSet);

        private volatile IReadOnlyList<VivRateLimitRule> _discovered = [];
        private volatile Snapshot? _snapshot;
        private volatile RateLimitRuleSet? _builtInDefault;

        private readonly object _optionErrorLock = new object();
        private string? _lastOptionError;

        public RateLimitRuleSetProvider(
            IOptionsMonitor<VivRateLimitOptions> options,
            IServiceProvider serviceProvider,
            IEnumerable<IVivRateLimitDimensionProvider>? customDimensions = null)
        {
            _options = options;
            _serviceProvider = serviceProvider;

            _customDimensions = new Dictionary<string, IVivRateLimitDimensionProvider>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in customDimensions ?? [])
            {
                var name = (provider?.Name ?? string.Empty).Trim();
                if (name.Length == 0 || _customDimensions.ContainsKey(name))
                {
                    continue;
                }

                _customDimensions[name] = provider!;
            }
        }

        /// <summary>按维度名找网关注册的自定义维度取值器；未注册返回 null</summary>
        public IVivRateLimitDimensionProvider? FindCustomDimension(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return _customDimensions.TryGetValue(name.Trim(), out var provider) ? provider : null;
        }

        /// <summary>整份替换“子服务声明”的规则快照（调用方只在内容变化时调用，避免无谓重编译）</summary>
        public void UpdateDiscovered(IReadOnlyList<VivRateLimitRule> rules)
        {
            _discovered = rules;
        }

        public RateLimitRuleSet Current
        {
            get
            {
                VivRateLimitOptions options;
                try
                {
                    options = _options.CurrentValue;
                }
                catch (Exception ex)
                {
                    // 配置写坏了（如 Dimension 拼错）：沿用上一次成功编译的规则集；从未成功过就用内置默认规则。
                    // 不能把绑定异常抛到请求线程上——那会因为热重载里一个笔误把网关变成全量 500。
                    WarnOptionErrorOnce(ex.Message);
                    if (_snapshot is { } lastGood)
                    {
                        return lastGood.RuleSet;
                    }

                    return _builtInDefault ??= RateLimitRuleSet.Compile(null);
                }

                var discovered = _discovered;
                var snapshot = _snapshot;
                if (snapshot != null &&
                    ReferenceEquals(snapshot.Options, options) &&
                    ReferenceEquals(snapshot.Discovered, discovered))
                {
                    return snapshot.RuleSet;
                }

                var ruleSet = RateLimitRuleSet.Compile(options, discovered, _customDimensions.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
                _snapshot = new Snapshot(options, discovered, ruleSet);
                LogErrors(ruleSet);
                return ruleSet;
            }
        }

        private void WarnOptionErrorOnce(string message)
        {
            lock (_optionErrorLock)
            {
                if (string.Equals(_lastOptionError, message, StringComparison.Ordinal))
                {
                    return;
                }

                _lastOptionError = message;
            }

            if (_serviceProvider.GetService(typeof(ILoggerContract)) is ILoggerContract logger)
            {
                logger.Error($"限流配置绑定失败，已沿用上一次生效的限流规则：{message}");
            }
        }

        private void LogErrors(RateLimitRuleSet ruleSet)
        {
            if (ruleSet.Errors.Count == 0)
            {
                return;
            }

            if (_serviceProvider.GetService(typeof(ILoggerContract)) is not ILoggerContract logger)
            {
                return;
            }

            foreach (var error in ruleSet.Errors)
            {
                logger.Warning($"限流配置有问题：{error}");
            }
        }
    }
}
