using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Viv.Contracts.Abstractions.Models;
using Yarp.ReverseProxy.LoadBalancing;
using Yarp.ReverseProxy.Model;

namespace Viv.Engine.Gateway.LoadBalancing
{
    /// <summary>
    /// 网关负载均衡策略：长连接入口（<c>/ws/**</c>，含 SignalR negotiate 与原生 WS）按登录用户粘到同一副本，
    /// 其余 HTTP 请求照旧轮询。
    ///
    /// <para>key 是 <c>(SubjectId, UserId)</c>，不含 AppId —— 同一个用户的 PC / 小程序 / App
    /// 因此落到同一台 Kinna 实例上，路由目录（推送定向）和「发起端剔除 / 群消息本地投递」才有意义。
    /// 匿名请求或拿不到身份时退回轮询，不影响正常转发。</para>
    ///
    /// <para>选目的地前按 <c>DestinationId</c> 排序：各网关副本拿到的目标列表顺序可能不同，
    /// 不排序同一用户会哈希到不同下标上。目标健康状态变化时只影响被摘掉那部分键的映射
    /// （新连过来的用户换一台，旧连接自然 drain）。</para>
    /// </summary>
    public sealed class KinnaUserAffinityLoadBalancingPolicy : ILoadBalancingPolicy
    {
        /// <summary>与 <c>VivGatewayRouteBuilder</c> 里写进 ClusterConfig.LoadBalancingPolicy 的值一致</summary>
        public const string PolicyName = "VivKinnaUserAffinity";

        private const string LongConnectionPathPrefix = "/ws";

        private int _roundRobin = -1;

        public string Name => PolicyName;

        public DestinationState? PickDestination(
            HttpContext context,
            ClusterState cluster,
            IReadOnlyList<DestinationState> destinations)
        {
            if (destinations.Count == 0)
            {
                return null;
            }

            if (destinations.Count == 1)
            {
                return destinations[0];
            }

            if (IsLongConnectionPath(context.Request.Path) && ResolveUserKey(context.User) is { } userKey)
            {
                return PickByKey(destinations, userKey);
            }

            return destinations[NextRoundRobin(destinations.Count)];
        }

        internal static bool IsLongConnectionPath(PathString path)
            => path.StartsWithSegments(LongConnectionPathPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 从已认证的 JWT 里取 <c>SubjectId:UserId</c>；未认证、缺 claim、非正数一律返回 null。
        /// 必须用认证后的 User，不要读客户端可伪造的 <c>x-viv-*</c> 头。
        /// </summary>
        internal static string? ResolveUserKey(ClaimsPrincipal? user)
        {
            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var userIdRaw = user.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var subjectIdRaw = user.FindFirstValue(VivClaimTypes.SubjectId);

            if (!long.TryParse(userIdRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
            {
                return null;
            }

            if (!long.TryParse(subjectIdRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var subjectId) || subjectId <= 0)
            {
                return null;
            }

            return $"{subjectId.ToString(CultureInfo.InvariantCulture)}:{userId.ToString(CultureInfo.InvariantCulture)}";
        }

        /// <summary>
        /// 稳定哈希选目标。不能依赖 <see cref="string.GetHashCode()"/>：.NET 每次进程启动随机化，
        /// 不同网关副本会算出不同的下标，同一用户的两个 App 就会落到两台机器。
        /// </summary>
        internal static int PickIndex(int count, string key)
            => (int)(Fnv1a32(key) % (uint)count);

        private static DestinationState PickByKey(IReadOnlyList<DestinationState> destinations, string key)
        {
            // destinations 数量一般是个位数，每请求排一次可以忽略；
            // 若以后副本数上规模，可缓存排序结果按列表引用失效
            var ordered = destinations.Count <= 1
                ? destinations
                : destinations.OrderBy(d => d.DestinationId, StringComparer.Ordinal).ToArray();

            return ordered[PickIndex(ordered.Count, key)];
        }

        private int NextRoundRobin(int count)
        {
            var next = Interlocked.Increment(ref _roundRobin);
            return (int)(unchecked((uint)next) % (uint)count);
        }

        private static uint Fnv1a32(string value)
        {
            const uint offsetBasis = 2166136261;
            const uint prime = 16777619;

            var hash = offsetBasis;
            foreach (var b in Encoding.UTF8.GetBytes(value))
            {
                hash ^= b;
                hash *= prime;
            }

            return hash;
        }
    }
}
