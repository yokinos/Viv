using DotNet.Testcontainers.Builders;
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
    /// 真 RabbitMQ broker 端到端回归：确认传输适配层重构（AddVivWolverine → RabbitMqTransportAdapter）
    /// 之后原有 fanout exchange + 每服务队列 + 消费链路行为不变。
    ///
    /// 默认跳过（<see cref="DockerFactAttribute"/>），要跑：
    /// <c>VIV_CONTAINER_TESTS=1 dotnet test src/Test/Viv.Nana.Tests --filter RabbitIntegrationTests</c>
    /// 容器镜像默认 rabbitmq:4.0-management（本地已有），可用环境变量 VIV_RABBIT_IMAGE 覆盖。
    /// </summary>
    [Collection("NanaBrokerIntegration")]
    public class RabbitIntegrationTests
    {
        [DockerFact]
        public async Task RabbitMQ_共享队列_端到端发布消费()
        {
            var image = Environment.GetEnvironmentVariable("VIV_RABBIT_IMAGE") ?? "rabbitmq:4.0-management";
            await using var container = new ContainerBuilder()
                .WithImage(image)
                .WithEnvironment("RABBITMQ_DEFAULT_USER", "viv")
                .WithEnvironment("RABBITMQ_DEFAULT_PASS", "viv77")
                .WithPortBinding(5672, true)
                .WithWaitStrategy(Wait.ForUnixContainer()
                    .UntilMessageIsLogged("Server startup complete"))
                .Build();

            await container.StartAsync();
            var port = container.GetMappedPublicPort(5672);

            NanaProbeConsumer.Received.Clear();

            var nana = new NanaOptions
            {
                Provider = MqProvider.RabbitMq,
                RabbitMq = new RabbitMqOptions
                {
                    Host = "127.0.0.1",
                    Port = port,
                    UserName = "viv",
                    Password = "viv77",
                    VirtualHost = "/"
                },
                ConsumerTypes =
                [
                    new FilterTypeOptions
                    {
                        AssemblyName = "Viv.Nana.Tests",
                        Namespace = "Viv.Nana.Tests.IntegrationProbe",
                        ClassNameEndsWith = "Consumer"
                    }
                ],
                RetryCount = 1
            };

            var builder = Host.CreateApplicationBuilder();
            builder.Logging.ClearProviders();

            var context = new TestContext { Snapshot = new VivContextContent { AppId = 1, SubjectId = 42 } };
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

            using var host = builder.Build();
            await host.StartAsync();

            try
            {
                using (var scope = host.Services.CreateScope())
                {
                    var publisher = scope.ServiceProvider.GetRequiredService<IVivEventPublisher>();
                    Assert.True(await publisher.PublishAsync(new TestApexEvent { Payload = "hello-rabbit" }));
                }

                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (DateTime.UtcNow < deadline && NanaProbeConsumer.Received.IsEmpty)
                    await Task.Delay(200);

                Assert.True(NanaProbeConsumer.Received.TryDequeue(out var received), "20 秒内未收到 RabbitMQ 消息");
                Assert.Equal("hello-rabbit", received.Payload);
                Assert.Equal(42, received.SubjectId);
            }
            finally
            {
                await host.StopAsync();
            }
        }
    }
}
