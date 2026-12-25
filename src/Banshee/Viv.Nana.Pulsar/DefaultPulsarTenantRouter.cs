using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// 默认 Pulsar 租户路由：兜底 <see cref="PulsarOptions.Tenant"/>/<see cref="PulsarOptions.Namespace"/>，
    /// 叠加可选的静态规则（<see cref="PulsarOptions.Routes"/>，按 AppId / SubjectId 匹配，先匹配先赢）。
    ///
    /// 覆盖常见三种隔离形态，都只是配置：
    /// 全部业务租户共用一个命名空间（不配 Routes）＝ 与 RabbitMQ 单 vhost 等价；
    /// 按 namespace 隔离（同 Tenant 不同 Namespace，如 public/tenant-1001）；
    /// 按 tenant 隔离（不同 Tenant，不同 Namespace）。
    /// 规则都不命中回落到兜底目标。
    /// </summary>
    public sealed class DefaultPulsarTenantRouter : IPulsarTenantRouter
    {
        private readonly PulsarNamespaceRef _fallback;
        private readonly IReadOnlyList<Route> _routes;

        public DefaultPulsarTenantRouter(NanaOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            var pulsar = options.Pulsar ?? throw new InvalidOperationException("NanaOptions.Pulsar 为空");

            _fallback = PulsarTopology.ValidateRef(pulsar.Tenant, pulsar.Namespace, "Pulsar.Tenant/Namespace");

            var routes = new List<Route>();
            var allTargets = new List<PulsarNamespaceRef> { _fallback };

            foreach (var rule in pulsar.Routes ?? [])
            {
                if (rule.AppId is null && rule.SubjectId is null)
                    throw new InvalidOperationException(
                        "Pulsar.Routes 中存在 AppId 与 SubjectId 都为空的规则：至少填一个，否则请直接用 Pulsar.Tenant/Namespace 兜底");

                var target = PulsarTopology.ValidateRef(rule.Tenant, rule.Namespace, "Pulsar.Routes");
                routes.Add(new Route(rule.AppId, rule.SubjectId, target));

                // 订阅/发送端点按目标去重；同一目标配多条规则只注册一次
                if (!allTargets.Contains(target))
                    allTargets.Add(target);
            }

            _routes = routes;
            AllTargets = allTargets;
        }

        public IReadOnlyList<PulsarNamespaceRef> AllTargets { get; }

        public PulsarNamespaceRef Resolve(PulsarRouteContext context)
        {
            foreach (var route in _routes)
            {
                if (route.AppId is { } appId && appId != context.AppId) continue;
                if (route.SubjectId is { } subjectId && subjectId != context.SubjectId) continue;
                return route.Target;
            }

            return _fallback;
        }

        private readonly record struct Route(long? AppId, long? SubjectId, PulsarNamespaceRef Target);
    }
}
