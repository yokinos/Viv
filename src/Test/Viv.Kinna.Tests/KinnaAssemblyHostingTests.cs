using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Viv.Contracts.Abstractions.Models;
using Viv.Fakes;
using Viv.Kinna.Connections;
using Viv.Kinna.Dispatch;
using Viv.Kinna.Extensions;
using Viv.Kinna.Hosting;
using Viv.Kinna.Ports;
using Viv.Kinna.SignalR;
using Viv.Log;

namespace Viv.Kinna.Tests
{
    /// <summary>
    /// 程序集级自动装配：调用端只给一个装配类型（<see cref="KinnaAssemblyMarker"/>），
    /// 框架扫描程序集里的 Hub，一次装齐核心 + 两个传输 + 推送器 + 端口，并在启动期拒绝漏配。
    /// </summary>
    public class KinnaAssemblyHostingTests
    {
        /// <summary>装配类型：只用来圈定扫描范围（Viv.Kinna.Tests 程序集）。</summary>
        public sealed class KinnaAssemblyMarker;

        public sealed class AutoHubA : KinnaHubBase<AutoHubA>
        {
            public AutoHubA(
                IKinnaConnectionCoordinator<AutoHubA> coordinator,
                IKinnaAdmission<AutoHubA> admission,
                IKinnaIdentityResolver<AutoHubA> identity,
                ILoggerContract logger)
                : base(coordinator, admission, identity, logger)
            {
            }
        }

        public sealed class AutoHubB : KinnaHubBase<AutoHubB>
        {
            public AutoHubB(
                IKinnaConnectionCoordinator<AutoHubB> coordinator,
                IKinnaAdmission<AutoHubB> admission,
                IKinnaIdentityResolver<AutoHubB> identity,
                ILoggerContract logger)
                : base(coordinator, admission, identity, logger)
            {
            }
        }

        /// <summary>普通 SignalR Hub：没有继承 KinnaHubBase，不该被自动装配（只告警）。</summary>
        public sealed class PlainHub : Hub
        {
        }

        public sealed class AutoEvent
        {
        }

        public sealed class AutoPusher : IKinnaPusher<AutoHubA, AutoEvent>
        {
            public KinnaPushPlan? Plan(AutoEvent evt, KinnaPushContext? context) => null;
        }

        public sealed class TestIdentityResolver<THub> : IKinnaIdentityResolver<THub> where THub : class
        {
            public Task<VivContextContent?> ResolveAsync(HttpContext context)
                => Task.FromResult<VivContextContent?>(null);
        }

        public sealed class TestAdmission<THub> : IKinnaAdmission<THub> where THub : class
        {
            public Task<KinnaAdmissionResult> CheckAsync(
                VivContextContent? identity,
                CancellationToken cancellationToken = default)
                => Task.FromResult(KinnaAdmissionResult.Allow());
        }

        private static ServiceCollection NewServices(RecordingLogger? logger = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<ILoggerContract>(logger ?? new RecordingLogger());
            return services;
        }

        [Fact]
        public void 自动扫描_只装配自闭合的KinnaHub()
        {
            var services = NewServices();
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.Admission = typeof(TestAdmission<>);
            });

            using var provider = services.BuildServiceProvider();
            var catalog = provider.GetRequiredService<IKinnaHubCatalog>();

            Assert.Contains(typeof(AutoHubA), catalog.HubTypes);
            Assert.Contains(typeof(AutoHubB), catalog.HubTypes);
            Assert.DoesNotContain(typeof(PlainHub), catalog.HubTypes);
        }

        [Fact]
        public void 自动扫描_固定按SignalR在前WebSockets在后注册传输()
        {
            var services = NewServices();
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.Admission = typeof(TestAdmission<>);
            });

            using var provider = services.BuildServiceProvider();
            var transports = provider.GetServices<IKinnaTransport<AutoHubA>>().ToList();

            Assert.Equal(2, transports.Count);
            Assert.Equal("SignalRKinnaTransport`1", transports[0].GetType().Name);
            Assert.Equal("WebSocketKinnaTransport`1", transports[1].GetType().Name);
        }

        [Fact]
        public void 自动扫描_开放泛型端口按Hub闭合注册并扫到Pusher()
        {
            var services = NewServices();
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.Admission = typeof(TestAdmission<>);
            });

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.IsType<TestIdentityResolver<AutoHubA>>(provider.GetRequiredService<IKinnaIdentityResolver<AutoHubA>>());
            Assert.IsType<TestIdentityResolver<AutoHubB>>(provider.GetRequiredService<IKinnaIdentityResolver<AutoHubB>>());
            Assert.IsType<TestAdmission<AutoHubA>>(scope.ServiceProvider.GetRequiredService<IKinnaAdmission<AutoHubA>>());
            Assert.IsType<TestAdmission<AutoHubB>>(scope.ServiceProvider.GetRequiredService<IKinnaAdmission<AutoHubB>>());
            Assert.IsType<AutoPusher>(scope.ServiceProvider.GetRequiredService<IKinnaPusher<AutoHubA, AutoEvent>>());
        }

        [Fact]
        public async Task 端口守卫_未配准入时拒绝启动()
        {
            var services = NewServices();
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
            });

            using var provider = services.BuildServiceProvider();
            var guard = provider.GetServices<IHostedService>()
                .Single(x => x.GetType().Name == "KinnaAssemblyPortGuard");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => guard.StartAsync(CancellationToken.None));
            Assert.Contains("AllowDefaultAdmission", ex.Message);
        }

        [Fact]
        public async Task 端口守卫_允许默认准入时启动通过并告警未继承基类的Hub()
        {
            var logger = new RecordingLogger();
            var services = NewServices(logger);
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.AllowDefaultAdmission = true;
            });

            using var provider = services.BuildServiceProvider();
            var guard = provider.GetServices<IHostedService>()
                .Single(x => x.GetType().Name == "KinnaAssemblyPortGuard");

            await guard.StartAsync(CancellationToken.None);
            Assert.Contains(logger.Warnings, warning => warning.Contains(nameof(PlainHub)));
        }

        [Fact]
        public async Task 端口守卫_配置准入后拒绝启动的不会触发()
        {
            var services = NewServices();
            services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.Admission = typeof(TestAdmission<>);
            });

            using var provider = services.BuildServiceProvider();
            var guard = provider.GetServices<IHostedService>()
                .Single(x => x.GetType().Name == "KinnaAssemblyPortGuard");

            await guard.StartAsync(CancellationToken.None);
        }

        [Fact]
        public void 装配类型所在程序集没有Hub时注册期直接抛错()
        {
            var services = new ServiceCollection();

            var ex = Assert.Throws<InvalidOperationException>(
                () => services.AddKinnaFromAssembly<KinnaAssemblyOptions>());
            Assert.Contains("没有找到继承 KinnaHubBase<Self> 的 Hub 类型", ex.Message);
        }

        [Fact]
        public void 端口选项不是单参数开放泛型时注册期抛错()
        {
            var services = new ServiceCollection();

            var ex = Assert.Throws<InvalidOperationException>(
                () => services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
                {
                    options.IdentityResolver = typeof(TestIdentityResolver<AutoHubA>);
                }));
            Assert.Contains("开放泛型定义", ex.Message);
        }

        [Fact]
        public async Task 自动装配后MapKinnaHubs按配置为每个Hub挂两种端点()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<ILoggerContract>(new RecordingLogger());
            builder.Services.AddKinnaFromAssembly<KinnaAssemblyMarker>(options =>
            {
                options.IdentityResolver = typeof(TestIdentityResolver<>);
                options.Admission = typeof(TestAdmission<>);
                options.ConfigureHub = (hubType, hubOptions) =>
                {
                    hubOptions.HubPath = $"/hubs/{hubType.Name}";
                    hubOptions.WebSocketPath = $"/ws/{hubType.Name}";
                };
            });

            await using var app = builder.Build();
            app.MapKinnaHubs();

            var routes = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(endpoint => endpoint.RoutePattern.RawText)
                .ToList();

            Assert.Contains("/hubs/AutoHubA", routes);
            Assert.Contains("/ws/AutoHubA", routes);
            Assert.Contains("/hubs/AutoHubB", routes);
            Assert.Contains("/ws/AutoHubB", routes);
        }
    }
}
