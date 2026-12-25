using Viv.Contracts.Abstractions.Models;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Pulsar;
using Viv.Nana.Transport;

namespace Viv.Nana.Tests
{
    /// <summary>
    /// Pulsar 租户路由抽象：业务上下文 → tenant/namespace 的映射策略与启动期校验。
    /// 重点守三件事：默认全部回落一个目标（与 RabbitMQ 单 vhost 等价）；
    /// 映射粒度是 tenant/namespace 二元组而不是只认 Tenant；
    /// 目标集必须启动期可枚举、可校验（否则订阅/发送端点注册不出来）。
    /// </summary>
    public class PulsarTenantRouterTests
    {
        private static NanaOptions Options(Action<PulsarOptions>? configure = null)
        {
            var options = new NanaOptions { Provider = MqProvider.Pulsar };
            configure?.Invoke(options.Pulsar);
            return options;
        }

        private static PulsarRouteContext Context(long appId = 0, long subjectId = 0)
            => new(typeof(TestApexEvent), new VivContextContent { AppId = appId, SubjectId = subjectId });

        [Fact]
        public void 无规则_全部回落默认目标且AllTargets只有默认()
        {
            var router = new DefaultPulsarTenantRouter(Options());

            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(Context(1, 2)));
            Assert.Equal([new PulsarNamespaceRef("public", "default")], router.AllTargets);
        }

        [Fact]
        public void 空上下文也走默认目标()
        {
            var router = new DefaultPulsarTenantRouter(Options());

            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(new PulsarRouteContext(typeof(TestApexEvent), null)));
        }

        [Fact]
        public void 按SubjectId映射到独立Namespace_同Tenant不同Namespace也可隔离()
        {
            var router = new DefaultPulsarTenantRouter(Options(p =>
            {
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 1001, Tenant = "public", Namespace = "tenant-1001" });
            }));

            Assert.Equal(new PulsarNamespaceRef("public", "tenant-1001"), router.Resolve(Context(subjectId: 1001)));
            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(Context(subjectId: 2002)));
        }

        [Fact]
        public void 按AppId映射到独立Tenant()
        {
            var router = new DefaultPulsarTenantRouter(Options(p =>
            {
                p.Routes.Add(new PulsarRouteOptions { AppId = 7, Tenant = "viv-apex", Namespace = "prod" });
            }));

            Assert.Equal(new PulsarNamespaceRef("viv-apex", "prod"), router.Resolve(Context(appId: 7)));
            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(Context(appId: 8, subjectId: 7)));
        }

        [Fact]
        public void AppId与SubjectId同时填_必须同时满足()
        {
            var router = new DefaultPulsarTenantRouter(Options(p =>
            {
                p.Routes.Add(new PulsarRouteOptions { AppId = 7, SubjectId = 1001, Tenant = "vip", Namespace = "vip" });
            }));

            Assert.Equal(new PulsarNamespaceRef("vip", "vip"), router.Resolve(Context(7, 1001)));
            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(Context(7, 9999)));
            Assert.Equal(new PulsarNamespaceRef("public", "default"), router.Resolve(Context(8, 1001)));
        }

        [Fact]
        public void 规则先匹配先赢()
        {
            var router = new DefaultPulsarTenantRouter(Options(p =>
            {
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 1001, Tenant = "t1", Namespace = "ns1" });
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 1001, Tenant = "t2", Namespace = "ns2" });
            }));

            Assert.Equal(new PulsarNamespaceRef("t1", "ns1"), router.Resolve(Context(subjectId: 1001)));
        }

        [Fact]
        public void AllTargets包含兜底目标且按命名空间去重()
        {
            var router = new DefaultPulsarTenantRouter(Options(p =>
            {
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 1, Tenant = "public", Namespace = "a" });
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 2, Tenant = "public", Namespace = "a" });
                p.Routes.Add(new PulsarRouteOptions { SubjectId = 3, Tenant = "t", Namespace = "default" });
            }));

            Assert.Equal(
                [
                    new PulsarNamespaceRef("public", "default"),
                    new PulsarNamespaceRef("public", "a"),
                    new PulsarNamespaceRef("t", "default")
                ],
                router.AllTargets);
        }

        [Fact]
        public void 规则两个维度都为空_构造即抛()
        {
            var options = Options(p => p.Routes.Add(new PulsarRouteOptions { Tenant = "t", Namespace = "ns" }));

            var ex = Assert.Throws<InvalidOperationException>(() => new DefaultPulsarTenantRouter(options));
            Assert.Contains("至少填一个", ex.Message);
        }

        [Theory]
        [InlineData("", "default")]
        [InlineData("has space", "default")]
        [InlineData("public", "")]
        [InlineData("public", "bad/ns")]
        public void 非法tenant或namespace_构造即抛(string tenant, string ns)
        {
            var options = Options(p =>
            {
                p.Tenant = tenant;
                p.Namespace = ns;
            });

            Assert.Throws<InvalidOperationException>(() => new DefaultPulsarTenantRouter(options));
        }

        [Fact]
        public void 自定义路由器_按类型名实例化并拿到配置()
        {
            var options = Options(p => p.TenantRouter = typeof(FixedPulsarRouter).FullName);

            var router = PulsarTenantRouterFactory.Create(options);

            var fixedRouter = Assert.IsType<FixedPulsarRouter>(router);
            Assert.Same(options, fixedRouter.CtorOptions);
            Assert.Equal(new PulsarNamespaceRef("fixed", "fixed-ns"), router.Resolve(Context()));
        }

        [Fact]
        public void 自定义路由器类型不存在_启动期抛()
        {
            var options = Options(p => p.TenantRouter = "No.Such.RouterType");

            var ex = Assert.Throws<InvalidOperationException>(() => PulsarTenantRouterFactory.Create(options));
            Assert.Contains("找不到", ex.Message);
        }

        [Fact]
        public void 自定义路由器未实现接口_启动期抛()
        {
            var options = Options(p => p.TenantRouter = typeof(NotAPulsarRouter).FullName);

            var ex = Assert.Throws<InvalidOperationException>(() => PulsarTenantRouterFactory.Create(options));
            Assert.Contains(nameof(IPulsarTenantRouter), ex.Message);
        }

        [Fact]
        public void 路由器构造抛错_原样冒泡而不是包成反射异常()
        {
            var options = Options(p => p.TenantRouter = typeof(ThrowingCtorPulsarRouter).FullName);

            var ex = Assert.Throws<InvalidOperationException>(() => PulsarTenantRouterFactory.Create(options));
            Assert.Equal("boom", ex.Message);
        }

        [Fact]
        public void AllTargets为空_校验抛()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                PulsarTopology.ValidateTargets([], "test-router"));
            Assert.Contains("AllTargets 为空", ex.Message);
        }

        [Fact]
        public void AllTargets有重复_校验抛()
        {
            PulsarNamespaceRef a = new("public", "default");
            var ex = Assert.Throws<InvalidOperationException>(() =>
                PulsarTopology.ValidateTargets([a, a], "test-router"));
            Assert.Contains("重复", ex.Message);
        }
    }

    public sealed class FixedPulsarRouter : IPulsarTenantRouter
    {
        public FixedPulsarRouter(NanaOptions options) => CtorOptions = options;

        public NanaOptions CtorOptions { get; }

        public IReadOnlyList<PulsarNamespaceRef> AllTargets { get; } = [new PulsarNamespaceRef("fixed", "fixed-ns")];

        public PulsarNamespaceRef Resolve(PulsarRouteContext context) => new("fixed", "fixed-ns");
    }

    public sealed class NotAPulsarRouter
    {
    }

    public sealed class ThrowingCtorPulsarRouter : IPulsarTenantRouter
    {
        public ThrowingCtorPulsarRouter(NanaOptions options) => throw new InvalidOperationException("boom");

        public IReadOnlyList<PulsarNamespaceRef> AllTargets { get; } = [];

        public PulsarNamespaceRef Resolve(PulsarRouteContext context) => default;
    }
}
