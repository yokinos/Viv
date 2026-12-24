using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Viv.Engine.Hosting.Options;

namespace Viv.Engine.Hosting.RateLimit
{
    /// <summary>
    /// 子服务对外发布的限流规则清单（<c>GET /_viv/ratelimits</c>）。
    /// 由 <c>RunVivApi</c> 自动映射，网关轮询拉取；不是给业务客户端用的接口。
    ///
    /// <see cref="GeneratedAtUnixMs"/> 是清单生成时刻（进程启动时）：网关在同一服务有多个副本
    /// （滚动发布期间新旧版本并存）时取生成时刻最新的那一份。
    /// </summary>
    public sealed class VivRateLimitManifest
    {
        /// <summary>框架自动映射的清单端点路径（不经网关路由，仅内网直连服务可取）</summary>
        public const string EndpointPath = "/_viv/ratelimits";

        /// <summary>清单生成时刻（Unix 毫秒）</summary>
        public long GeneratedAtUnixMs { get; set; }

        /// <summary>规则列表（不含服务短名，网关拉取时按来源服务盖章）</summary>
        public List<VivRateLimitRule> Rules { get; set; } = [];
    }

    internal static class VivRateLimitManifestJson
    {
        public static readonly JsonSerializerOptions Options = Create();

        private static JsonSerializerOptions Create()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }

    /// <summary>
    /// 扫描已映射端点上的 <see cref="VivRateLimitAttribute"/>，生成 <see cref="VivRateLimitManifest"/>。
    /// 规则名不合法或重复直接在启动期抛 —— 特性是写死在代码里的，配错应该当场暴露而不是悄悄少一条限流。
    /// </summary>
    internal static class VivRateLimitManifestBuilder
    {
        public static VivRateLimitManifest Build(IEnumerable<EndpointDataSource> dataSources, DateTimeOffset now)
            => Build(dataSources.SelectMany(ds => ds.Endpoints), now);

        public static VivRateLimitManifest Build(IEnumerable<Endpoint> endpoints, DateTimeOffset now)
        {
            var rules = new List<VivRateLimitRule>();
            var origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var endpoint in endpoints)
            {
                if (endpoint is not RouteEndpoint routeEndpoint)
                {
                    continue;
                }

                if (routeEndpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action)
                {
                    continue;
                }

                var path = BuildPathPattern(routeEndpoint);
                var httpMethods = routeEndpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
                var actionOrigin = $"{action.ControllerName}.{action.ActionName}";

                var actionAttributes = action.MethodInfo?.GetCustomAttributes<VivRateLimitAttribute>(inherit: true) ?? [];
                var controllerAttributes = action.ControllerTypeInfo?.GetCustomAttributes<VivRateLimitAttribute>(inherit: true) ?? [];
                if (!actionAttributes.Any() && !controllerAttributes.Any())
                {
                    continue;
                }

                // 启动期校验：网关只给 /{短名}/api/** 生成限流匹配，标在其它路由上前端永远打不到
                if (!IsApiPath(path))
                {
                    throw new InvalidOperationException(
                        $"[VivRateLimit] 只能标在 /api 路由的接口上：{actionOrigin} 的路由是 '{path}'，网关不会匹配到它");
                }

                // 自动命名序号：同一动作上的自动命名特性（方法级 + 控制器级）按声明顺序从 1 递增，
                // 显式指定 Name 的不占序号
                var autoSequence = 0;

                // 方法上的特性：给了规则名原样使用；没给自动生成 {controller}-{action}-{序号}
                foreach (var attribute in actionAttributes)
                {
                    ValidateAttribute(attribute, actionOrigin);

                    var rawName = string.IsNullOrWhiteSpace(attribute.Name)
                        ? $"{action.ControllerName}-{action.ActionName}-{++autoSequence}"
                        : attribute.Name;
                    AddRule(rules, origins, attribute, rawName, path, attribute.Methods, httpMethods, actionOrigin);
                }

                // 控制器上的特性：控制器下每个 Action 各生成一条。
                // 给了规则名拼动作名（{Name}-{action}）；没给就用 {controller}-{action}-{序号}
                foreach (var attribute in controllerAttributes)
                {
                    ValidateAttribute(attribute, actionOrigin);

                    var rawName = string.IsNullOrWhiteSpace(attribute.Name)
                        ? $"{action.ControllerName}-{action.ActionName}-{++autoSequence}"
                        : $"{attribute.Name}-{action.ActionName}";
                    AddRule(rules, origins, attribute, rawName, path, attribute.Methods, httpMethods, actionOrigin);
                }
            }

            return new VivRateLimitManifest
            {
                GeneratedAtUnixMs = now.ToUnixTimeMilliseconds(),
                Rules = rules
            };
        }

        /// <summary>
        /// 启动期校验特性参数：写错的配置应该让服务起不来，而不是悄悄生成一条永远不生效/口径不对的规则。
        /// </summary>
        private static void ValidateAttribute(VivRateLimitAttribute attribute, string origin)
        {
            if (attribute.Window <= 0)
            {
                throw new InvalidOperationException($"[VivRateLimit] Window 必须大于 0：{origin}（当前 {attribute.Window}）");
            }

            if (attribute.QueueLimit < 0)
            {
                throw new InvalidOperationException($"[VivRateLimit] QueueLimit 不能小于 0：{origin}（当前 {attribute.QueueLimit}）");
            }

            if (!Enum.IsDefined(attribute.Dimension))
            {
                throw new InvalidOperationException($"[VivRateLimit] Dimension 不合法：{origin}（当前 {attribute.Dimension}）");
            }

            if (attribute.Methods is { Length: > 0 } methods && methods.Any(string.IsNullOrWhiteSpace))
            {
                throw new InvalidOperationException($"[VivRateLimit] Methods 不能包含空值：{origin}");
            }

            var customDimension = string.IsNullOrWhiteSpace(attribute.CustomDimension)
                ? null
                : attribute.CustomDimension.Trim().ToLowerInvariant();

            if (attribute.Dimension == VivRateLimitDimension.Custom)
            {
                if (customDimension == null)
                {
                    throw new InvalidOperationException(
                        $"[VivRateLimit] Dimension 为 Custom 时必须指定 CustomDimension（如 device）：{origin}");
                }

                if (customDimension.Length > 64 || !customDimension.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_'))
                {
                    throw new InvalidOperationException(
                        $"[VivRateLimit] CustomDimension 不合法：'{attribute.CustomDimension}'（{origin}）。只允许字母、数字、- 和 _");
                }
            }
            else if (customDimension != null)
            {
                throw new InvalidOperationException(
                    $"[VivRateLimit] 只有 Dimension 为 Custom 时才能指定 CustomDimension：{origin}");
            }
        }

        private static bool IsApiPath(string path)
            => path.Equals("/api", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);

        private static void AddRule(
            List<VivRateLimitRule> rules,
            Dictionary<string, string> origins,
            VivRateLimitAttribute attribute,
            string rawName,
            string path,
            string[]? attributeMethods,
            IReadOnlyList<string>? actionMethods,
            string origin)
        {
            var name = NormalizeNameOrThrow(rawName, origin);
            if (origins.TryGetValue(name, out var existing))
            {
                var detail = string.Equals(existing, origin, StringComparison.Ordinal)
                    ? $"{origin} 重复声明了同名规则，或同一个动作映射了多条路由"
                    : $"{existing} 与 {origin}";
                throw new InvalidOperationException(
                    $"[VivRateLimit] 规则名重复：'{name}'（{detail}）。规则名会进计数键，服务内必须唯一；" +
                    "若是动作重载/多路由导致的自动命名重名，请显式指定 Name");
            }

            origins[name] = origin;

            var methods = attributeMethods is { Length: > 0 }
                ? attributeMethods.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).ToList()
                : actionMethods is { Count: > 0 } ? actionMethods.ToList() : null;

            rules.Add(new VivRateLimitRule
            {
                Name = name,
                Path = path,
                Methods = methods,
                Dimension = attribute.Dimension,
                CustomDimension = string.IsNullOrWhiteSpace(attribute.CustomDimension) ? null : attribute.CustomDimension.Trim().ToLowerInvariant(),
                PermitLimit = attribute.PermitLimit,
                Window = attribute.Window,
                QueueLimit = attribute.QueueLimit
            });
        }

        /// <summary>
        /// 端点模板 → 网关规则路径模式：统一带前导 <c>/</c>，catch-all（<c>{*rest}</c>）转成 <c>**</c>。
        /// 模板里的路由约束（<c>{id:int}</c>）不用剥，网关匹配器把任意 <c>{...}</c> 当单段通配。
        /// </summary>
        private static string BuildPathPattern(RouteEndpoint endpoint)
        {
            var raw = endpoint.RoutePattern.RawText;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "/";
            }

            var segments = raw.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => segment.StartsWith("{*", StringComparison.Ordinal) ? "**" : segment);

            return "/" + string.Join('/', segments);
        }

        private static string NormalizeNameOrThrow(string? raw, string origin)
        {
            var name = (raw ?? string.Empty).Trim().ToLowerInvariant();
            var valid = name.Length is > 0 and <= 64
                && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_');

            if (!valid)
            {
                throw new InvalidOperationException(
                    $"[VivRateLimit] 规则名不合法：'{raw}'（{origin}）。只允许小写字母、数字、- 和 _，长度 1~64");
            }

            return name;
        }
    }
}
