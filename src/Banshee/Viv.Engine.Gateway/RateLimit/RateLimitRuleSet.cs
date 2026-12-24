using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Viv.Engine.Hosting.Options;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 中间件在管道里的位置。身份类维度（user/appId/tenant）的 claims 只有认证后才有，
    /// 所以同一个中间件挂两次：认证前只跑 ip/global 规则，认证后跑身份类规则。
    /// </summary>
    internal enum RateLimitStage
    {
        PreAuth,
        PostAuth
    }

    /// <summary>
    /// 一次请求的限流归属：服务短名（仅 <c>/{短名}/api/**</c> 路由）、下游视角路径、HTTP 方法。
    /// 路径统一到「下游自己看到的路径」（<c>/apex/api/chat/send</c> → <c>/api/chat/send</c>），
    /// 规则里的 <c>Path</c> 按这个口径写。
    /// </summary>
    internal readonly record struct RateLimitTarget(string? Service, string Path, string Method);

    internal static class RateLimitTargetResolver
    {
        private const string ApiPrefix = "/api";

        public static RateLimitTarget Resolve(HttpContext context)
        {
            var path = context.Request.Path.Value ?? "/";
            var method = context.Request.Method;

            // 只把 /{短名}/api/** 当作接口请求。docs / ws / 其它路径保留网关原路径（Service = null），
            // 这样规则里写的 /api/** 模式不会误命中文档旁路。
            if (path.Length > 1 && path[0] == '/')
            {
                var rest = path.AsSpan(1);
                var slash = rest.IndexOf('/');
                if (slash > 0)
                {
                    var service = rest[..slash].ToString().ToLowerInvariant();
                    var remainder = path.Substring(1 + slash);
                    if (remainder.Equals(ApiPrefix, StringComparison.OrdinalIgnoreCase) ||
                        remainder.StartsWith(ApiPrefix + "/", StringComparison.OrdinalIgnoreCase))
                    {
                        return new RateLimitTarget(service, remainder, method);
                    }
                }
            }

            return new RateLimitTarget(null, path, method);
        }
    }

    /// <summary>编译后的规则：路径已拆段、方法已转集合，匹配时不做字符串切分和大小写规整。</summary>
    internal sealed class CompiledRateLimitRule
    {
        public required string Name { get; init; }

        /// <summary>服务短名（小写），null = 不限服务</summary>
        public string? Service { get; init; }

        /// <summary>路径模式（已拆段），null = 不限路径</summary>
        public string[]? PathSegments { get; init; }

        /// <summary>限定的 HTTP 方法，null = 不限方法</summary>
        public HashSet<string>? Methods { get; init; }

        public VivRateLimitDimension Dimension { get; init; }

        /// <summary>自定义维度名（小写），仅 Dimension = Custom 时有值</summary>
        public string? CustomDimension { get; init; }

        public int PermitLimit { get; init; }

        /// <summary>窗口秒数，已保证 ≥ 1</summary>
        public int Window { get; init; }

        public int QueueLimit { get; init; }

        /// <summary>默认规则没有匹配条件，对所有请求生效</summary>
        public bool IsDefault { get; init; }

        /// <summary>ip/global 在认证前就能算，其余维度（含 Custom）要等认证后拿 claims/HttpContext</summary>
        public RateLimitStage Stage => Dimension is VivRateLimitDimension.Ip or VivRateLimitDimension.Global
            ? RateLimitStage.PreAuth
            : RateLimitStage.PostAuth;

        public bool Matches(in RateLimitTarget target, RateLimitStage stage)
        {
            if (Stage != stage) return false;
            if (IsDefault) return true;
            if (Service != null && !Service.Equals(target.Service, StringComparison.OrdinalIgnoreCase)) return false;
            if (Methods != null && !Methods.Contains(target.Method)) return false;
            if (PathSegments != null && !RateLimitPathMatcher.IsMatch(PathSegments, target.Path)) return false;
            return true;
        }
    }

    internal static class RateLimitPathMatcher
    {
        /// <summary>
        /// 按 '/' 分段匹配：<c>*</c> 与 <c>{param}</c> 匹配单段，<c>**</c> 匹配 0 到多段，字面量不区分大小写。
        /// 尾斜杠与重复斜杠会被忽略（<c>/api/chat/</c> 与 <c>/api/chat</c> 等价）。
        /// </summary>
        public static bool IsMatch(string[] pattern, string path)
        {
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

            // glob 风格 DP：dp[j] = 当前模式段之前能否恰好匹配路径的前 j 段
            var dp = new bool[segments.Length + 1];
            var next = new bool[segments.Length + 1];
            dp[0] = true;

            foreach (var part in pattern)
            {
                Array.Clear(next, 0, next.Length);

                if (part == "**")
                {
                    // ** 吃掉 0..n 段：只要某个前缀 j 可达，j 之后全部可达
                    var reachable = false;
                    for (var j = 0; j <= segments.Length; j++)
                    {
                        reachable |= dp[j];
                        next[j] = reachable;
                    }
                }
                else
                {
                    for (var j = 0; j < segments.Length; j++)
                    {
                        if (dp[j] && SegmentMatches(part, segments[j]))
                        {
                            next[j + 1] = true;
                        }
                    }
                }

                (dp, next) = (next, dp);
            }

            return dp[segments.Length];
        }

        public static string[] SplitPattern(string pattern)
            => pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);

        private static bool SegmentMatches(string pattern, string segment)
        {
            if (pattern == "*") return true;

            // {param} 占位符匹配任意单段（不捕获，值不进计数键）
            if (pattern.Length >= 2 && pattern[0] == '{' && pattern[^1] == '}')
            {
                return true;
            }

            return string.Equals(pattern, segment, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// 配置快照编译产物。编译期就把非法规则剔掉并给出原因（热重载写错一条规则不应该让整个网关拒服务），
    /// 网关第一次用新快照时会把这些原因打成告警。
    /// </summary>
    internal sealed class RateLimitRuleSet
    {
        public const string DefaultRuleName = "default";

        private const int MaxNameLength = 100;

        private readonly CompiledRateLimitRule? _defaultRule;
        private readonly CompiledRateLimitRule[] _rules;
        private readonly RateLimitWhitelist _whitelist;

        public IReadOnlyList<string> Errors { get; }

        private RateLimitRuleSet(
            CompiledRateLimitRule? defaultRule,
            CompiledRateLimitRule[] rules,
            RateLimitWhitelist whitelist,
            IReadOnlyList<string> errors)
        {
            _defaultRule = defaultRule;
            _rules = rules;
            _whitelist = whitelist;
            Errors = errors;
        }

        /// <summary>
        /// 编译一份配置。缺省值兜底：<see cref="VivRateLimitOptions.DefaultRule"/> 为空时用内置默认（100 次 / 10 秒）。
        /// </summary>
        /// <param name="options">网关本地 viv.ratelimit.json 绑定的配置</param>
        /// <param name="discovered">
        /// 从子服务清单拉取并已命名空间化（<c>{短名}-{规则名}</c>、<c>Service = 短名</c>）的规则。
        /// 与本地规则同名时本地优先（可以覆盖阈值，也可以把 PermitLimit 改成 0 禁用），不报错。
        /// </param>
        /// <param name="knownCustomDimensions">
        /// 网关注册了实现的自定义维度名集合（不区分大小写）。null 表示不校验实现是否存在（单元测试直接编译时用）；
        /// 网关运行时传实际集合：规则引用了没注册的 CustomDimension 会报错并忽略该规则。
        /// </param>
        public static RateLimitRuleSet Compile(
            VivRateLimitOptions? options,
            IReadOnlyList<VivRateLimitRule>? discovered = null,
            IReadOnlySet<string>? knownCustomDimensions = null)
        {
            var errors = new List<string>();

            var defaultRule = CompileRule(
                options?.DefaultRule ?? new VivRateLimitRule { QueueLimit = 2 },
                DefaultRuleName,
                isDefault: true);

            var rules = new List<CompiledRateLimitRule>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultRuleName };

            foreach (var raw in options?.Rules ?? [])
            {
                if (raw == null)
                {
                    continue;
                }

                var name = NormalizeName(raw.Name);
                if (name == null)
                {
                    errors.Add($"限流规则名不合法：'{raw.Name}'（只允许小写字母、数字、-、_ 和 .，长度 1~{MaxNameLength}），该规则已忽略");
                    continue;
                }

                if (!usedNames.Add(name))
                {
                    errors.Add($"限流规则名重复或占用了保留名 '{DefaultRuleName}'：'{name}'，后出现的规则已忽略");
                    continue;
                }

                if (!ValidateCustomDimension(raw, name, knownCustomDimensions, errors))
                {
                    continue;
                }

                rules.Add(CompileRule(raw, name, isDefault: false));
            }

            if (discovered != null)
            {
                foreach (var raw in discovered)
                {
                    if (raw == null)
                    {
                        continue;
                    }

                    var name = NormalizeName(raw.Name);
                    if (name == null)
                    {
                        errors.Add($"子服务声明的限流规则名不合法：'{raw.Name}'，该规则已忽略");
                        continue;
                    }

                    // 本地同名规则优先：不重复登记，也不报错
                    if (!usedNames.Add(name))
                    {
                        continue;
                    }

                    if (!ValidateCustomDimension(raw, name, knownCustomDimensions, errors))
                    {
                        continue;
                    }

                    rules.Add(CompileRule(raw, name, isDefault: false));
                }
            }

            var whitelist = RateLimitWhitelist.Compile(options?.Whitelist);
            errors.AddRange(whitelist.Errors);

            return new RateLimitRuleSet(defaultRule, rules.ToArray(), whitelist, errors);
        }

        /// <summary>
        /// Custom 维度要求 CustomDimension 必填且已注册实现；非 Custom 规则配了 CustomDimension 视为配置错误。
        /// </summary>
        private static bool ValidateCustomDimension(
            VivRateLimitRule raw,
            string ruleName,
            IReadOnlySet<string>? knownCustomDimensions,
            List<string> errors)
        {
            var custom = string.IsNullOrWhiteSpace(raw.CustomDimension)
                ? null
                : raw.CustomDimension.Trim().ToLowerInvariant();

            if (raw.Dimension != VivRateLimitDimension.Custom)
            {
                if (custom != null)
                {
                    errors.Add($"限流规则 '{ruleName}' 的 Dimension 不是 Custom，却配置了 CustomDimension '{custom}'，该规则已忽略");
                    return false;
                }

                return true;
            }

            if (custom == null)
            {
                errors.Add($"限流规则 '{ruleName}' 的 Dimension 为 Custom，但没配 CustomDimension，该规则已忽略");
                return false;
            }

            var validName = custom.Length <= MaxNameLength && custom.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_');
            if (!validName)
            {
                errors.Add($"限流规则 '{ruleName}' 的 CustomDimension 不合法：'{raw.CustomDimension}'（只允许小写字母、数字、- 和 _）");
                return false;
            }

            if (knownCustomDimensions != null && !knownCustomDimensions.Contains(custom))
            {
                errors.Add($"限流规则 '{ruleName}' 使用了未注册的自定义维度实现：'{custom}'，该规则已忽略");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 该维度取值是否在白名单里。命中只豁免同维度规则（调用方跳过该条规则，不计数也不抛错）。
        /// </summary>
        public bool IsWhitelisted(VivRateLimitDimension dimension, string value)
            => _whitelist.Contains(dimension, value);

        /// <summary>
        /// 找出本次请求命中的规则：默认规则（如果属于这个阶段）+ 所有匹配的具名规则。
        /// 命中多条就都跑，任一超限即拒，不搞「最具体的规则替换默认规则」。
        /// </summary>
        public List<CompiledRateLimitRule> Match(RateLimitStage stage, in RateLimitTarget target)
        {
            var matched = new List<CompiledRateLimitRule>(2);

            if (_defaultRule != null && _defaultRule.Stage == stage)
            {
                matched.Add(_defaultRule);
            }

            foreach (var rule in _rules)
            {
                if (rule.Matches(in target, stage))
                {
                    matched.Add(rule);
                }
            }

            return matched;
        }

        private static CompiledRateLimitRule CompileRule(VivRateLimitRule raw, string name, bool isDefault)
        {
            string? service = string.IsNullOrWhiteSpace(raw.Service) ? null : raw.Service.Trim().ToLowerInvariant();

            string[]? pathSegments = null;
            if (!isDefault && !string.IsNullOrWhiteSpace(raw.Path))
            {
                pathSegments = RateLimitPathMatcher.SplitPattern(raw.Path.Trim());
            }

            HashSet<string>? methods = null;
            if (!isDefault && raw.Methods is { Count: > 0 })
            {
                methods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var method in raw.Methods)
                {
                    if (!string.IsNullOrWhiteSpace(method))
                    {
                        methods.Add(method.Trim());
                    }
                }

                if (methods.Count == 0)
                {
                    methods = null;
                }
            }

            return new CompiledRateLimitRule
            {
                Name = name,
                Service = isDefault ? null : service,
                PathSegments = pathSegments,
                Methods = methods,
                Dimension = raw.Dimension,
                CustomDimension = string.IsNullOrWhiteSpace(raw.CustomDimension) ? null : raw.CustomDimension.Trim().ToLowerInvariant(),
                PermitLimit = raw.PermitLimit,
                Window = Math.Max(1, raw.Window),
                QueueLimit = Math.Max(0, raw.QueueLimit),
                IsDefault = isDefault
            };
        }

        private static string? NormalizeName(string? raw)
        {
            var name = (raw ?? string.Empty).Trim().ToLowerInvariant();
            if (name.Length == 0 || name.Length > MaxNameLength)
            {
                return null;
            }

            foreach (var c in name)
            {
                if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '.'))
                {
                    return null;
                }
            }

            return name;
        }
    }
}
