using System.Buffers;
using DotNet.Testcontainers.Builders;
using DotPulsar;
using DotPulsar.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Models;
using Viv.Delusion.Magic;
using Viv.Fakes;
using Viv.Log;
using Viv.Nana.Abstractions;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Core;
using Viv.Nana.Tests.IntegrationProbe;

namespace Viv.Nana.Tests
{
    /// <summary>
    /// 真 Pulsar broker 端到端：走完整链路（AddVivWolverine → PulsarTransportAdapter →
    /// IPulsarTenantRouter → NanaEventPublisher → EndpointFor(topicPath) → VivConsumer），
    /// 并验证启动期命名空间校验（已建命名空间放行 / 缺失命名空间中止启动）。
    ///
    /// 默认跳过（<see cref="DockerFactAttribute"/>），要跑：
    /// <c>VIV_CONTAINER_TESTS=1 dotnet test src/Test/Viv.Nana.Tests --filter PulsarIntegrationTests</c>
    /// 容器镜像默认 apachepulsar/pulsar:latest，可用环境变量 VIV_PULSAR_IMAGE 覆盖；
    /// 已有现成 broker 时设 VIV_PULSAR_SERVICE_URL（如 pulsar://127.0.0.1:6650）与可选的
    /// VIV_PULSAR_ADMIN_URL（如 http://127.0.0.1:8080，缺省按 host:8080 推导）可跳过起容器。
    /// </summary>
    [Collection("NanaBrokerIntegration")]
    public class PulsarIntegrationTests
    {
        [DockerFact]
        public async Task Pulsar_共享订阅_端到端发布消费_并校验命名空间()
        {
            var image = Environment.GetEnvironmentVariable("VIV_PULSAR_IMAGE") ?? "apachepulsar/pulsar:latest";
            DotNet.Testcontainers.Containers.IContainer? container = null;
            string serviceUrl;
            string adminUrl;
            var externalUrl = Environment.GetEnvironmentVariable("VIV_PULSAR_SERVICE_URL");
            if (!string.IsNullOrWhiteSpace(externalUrl))
            {
                serviceUrl = externalUrl;
                adminUrl = Environment.GetEnvironmentVariable("VIV_PULSAR_ADMIN_URL")
                    ?? $"http://{new Uri(externalUrl).Host}:8080";
            }
            else
            {
                container = new ContainerBuilder()
                    .WithImage(image)
                    .WithCommand("bin/pulsar", "standalone")
                    .WithPortBinding(6650, true)
                    .WithPortBinding(8080, true)
                    .WithWaitStrategy(Wait.ForUnixContainer()
                        .UntilMessageIsLogged("Started Pulsar Broker service"))
                    .Build();
                await container.StartAsync();
                serviceUrl = $"pulsar://127.0.0.1:{container.GetMappedPublicPort(6650)}";
                adminUrl = $"http://127.0.0.1:{container.GetMappedPublicPort(8080)}";
            }

            await using var _ = container;

            // 容器日志出现 "Started Pulsar Broker service" 时命名空间元数据可能还没加载完，
            // 此时直连会得到 Namespace not found。用真实 producer 握手确认数据面就绪再起宿主。
            if (container is not null)
            {
                await WaitForPulsarNamespaceReadyAsync(serviceUrl);
                // Pulsar 只会自动建 topic，不会自动建 namespace：路由目标必须由管理侧预先建好
                await container.ExecAsync(["bin/pulsar-admin", "namespaces", "create", "public/vip"]);
            }

            NanaProbeConsumer.Received.Clear();

            var nana = new NanaOptions
            {
                Provider = MqProvider.Pulsar,
                Pulsar = new PulsarOptions
                {
                    ServiceUrl = serviceUrl,
                    AdminUrl = adminUrl,
                    Tenant = "public",
                    Namespace = "default",
                    // 多目标：SubjectId = 77 的业务租户走独立的 public/vip 命名空间，其余回落 public/default
                    Routes =
                    [
                        new PulsarRouteOptions { SubjectId = 77, Tenant = "public", Namespace = "vip" }
                    ]
                },
                ConsumerTypes = ProbeConsumerFilter(),
                RetryCount = 1
            };

            var context = new TestContext { Snapshot = new VivContextContent { AppId = 1, SubjectId = 42 } };
            using var host = BuildHost(nana, context);
            await host.StartAsync();

            try
            {
                using (var scope = host.Services.CreateScope())
                {
                    var publisher = scope.ServiceProvider.GetRequiredService<IVivEventPublisher>();
                    Assert.True(await publisher.PublishAsync(new TestApexEvent { Payload = "hello-pulsar" }));
                }

                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (DateTime.UtcNow < deadline && NanaProbeConsumer.Received.IsEmpty)
                    await Task.Delay(200);

                Assert.True(NanaProbeConsumer.Received.TryDequeue(out var received), "20 秒内未收到 Pulsar 消息");
                Assert.Equal("hello-pulsar", received.Payload);
                Assert.Equal(42, received.SubjectId);

                // 第二条：命中路由规则 → 发到 public/vip；订阅侧对 AllTargets 两个命名空间都建了监听
                context.Snapshot = new VivContextContent { AppId = 1, SubjectId = 77 };
                using (var scope = host.Services.CreateScope())
                {
                    var publisher = scope.ServiceProvider.GetRequiredService<IVivEventPublisher>();
                    Assert.True(await publisher.PublishAsync(new TestApexEvent { Payload = "hello-vip" }));
                }

                deadline = DateTime.UtcNow.AddSeconds(20);
                while (DateTime.UtcNow < deadline && NanaProbeConsumer.Received.IsEmpty)
                    await Task.Delay(200);

                Assert.True(NanaProbeConsumer.Received.TryDequeue(out var vipReceived), "20 秒内未收到 Pulsar vip 路由消息");
                Assert.Equal("hello-vip", vipReceived.Payload);
                Assert.Equal(77, vipReceived.SubjectId);
            }
            finally
            {
                await host.StopAsync();
            }

            // 缺失命名空间（public/missing 未创建）：启动期校验应直接中止宿主启动，并给出创建命令
            var invalidNana = new NanaOptions
            {
                Provider = MqProvider.Pulsar,
                Pulsar = new PulsarOptions
                {
                    ServiceUrl = serviceUrl,
                    AdminUrl = adminUrl,
                    Tenant = "public",
                    Namespace = "default",
                    Routes =
                    [
                        new PulsarRouteOptions { SubjectId = 88, Tenant = "public", Namespace = "missing" }
                    ]
                },
                ConsumerTypes = ProbeConsumerFilter(),
                RetryCount = 1
            };

            using var badHost = BuildHost(invalidNana, new TestContext());
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => badHost.StartAsync());
            Assert.Contains("public/missing", ex.Message);
            Assert.Contains("pulsar-admin namespaces create public/missing", ex.Message);
        }

        private static List<FilterTypeOptions> ProbeConsumerFilter() =>
        [
            new FilterTypeOptions
            {
                AssemblyName = "Viv.Nana.Tests",
                Namespace = "Viv.Nana.Tests.IntegrationProbe",
                ClassNameEndsWith = "Consumer"
            }
        ];

        private static IHost BuildHost(NanaOptions nana, TestContext context)
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Logging.ClearProviders();

            builder.Services.AddSingleton<IVivContext>(context);
            builder.Services.AddSingleton<ILoggerContract>(new RecordingLogger());
            builder.Services.AddSingleton<IOptions<NanaOptions>>(Microsoft.Extensions.Options.Options.Create(nana));
            builder.Services.AddSingleton(TestProxy.Create<IVivLocalEventBus>());
            builder.Services.AddSingleton(TestProxy.Create<IVivUnitOfWork>());
            builder.Services.AddSingleton(TestProxy.Create<IVivInbox>());
            builder.Services.AddScoped<VivConsumerDependency>();
            builder.Services.AddScoped<IVivEventPublisher, NanaEventPublisher>();
            builder.Services.AddScoped<NanaProbeConsumer>();
            builder.Services.AddVivWolverine(nana, null);

            return builder.Build();
        }

        private static async Task WaitForPulsarNamespaceReadyAsync(string serviceUrl)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var client = PulsarClient.Builder().ServiceUrl(new Uri(serviceUrl)).Build();
            try
            {
                while (true)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    try
                    {
                        var producer = client.CreateProducer(new ProducerOptions<ReadOnlySequence<byte>>(
                            "persistent://public/default/viv-readiness-probe", Schema.ByteSequence));
                        var state = await producer.StateChangedTo(ProducerState.Connected, TimeSpan.FromSeconds(2), cts.Token);
                        await producer.DisposeAsync();
                        if (state.ProducerState == ProducerState.Connected) return;
                    }
                    catch (OperationCanceledException) when (cts.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        // 还没就绪，继续重试
                    }

                    await Task.Delay(500, cts.Token);
                }
            }
            finally
            {
                await client.DisposeAsync();
            }
        }
    }
}
