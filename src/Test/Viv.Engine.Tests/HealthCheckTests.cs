using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Viv.Contracts.Enums;
using Viv.Contracts.Exceptions;
using Viv.Engine.HealthChecks;
using Viv.Fakes;
using Viv.Momo.Enums;
using Viv.Momo.Options;
using Viv.Nana.Transport.Pulsar;
using Viv.Nana.Transport.RabbitMq;
using Viv.Nana.Options;
using Viv.Redis;

namespace Viv.Engine.Tests;

/// <summary>
/// 健康检查的立场是「说结论」而不是「把异常甩出去」—— 甩出去整个 /health 变 500，
/// 反而看不出是哪一项挂了。这里用必然探不动的输入钉住这一点，不连真 Redis / 真库。
/// </summary>
public class HealthCheckTests
{
    /// <summary>HealthCheck 拿到一个调用即抛的 IRedisService，验证它返回 Unhealthy 而不是往外抛。</summary>
    private static IRedisService ThrowingRedis()
        => TestProxy.Create<IRedisService>(p =>
        {
            p.ThrowOnAnyCall = true;
            p.ThrowException = new VivConnectionException(VivConnType.Redis, "redis down");
        });

    [Fact]
    public async Task Redis探不动时返回Unhealthy而不是抛异常()
    {
        var result = await new RedisHealthCheck(ThrowingRedis()).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.NotNull(result.Exception);
    }

    [Fact]
    public async Task 未配主库连接串时返回Unhealthy()
    {
        var check = new DatabaseHealthCheck(Microsoft.Extensions.Options.Options.Create(new DatabaseOptions()));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("未配置主库连接字符串", result.Description);
    }

    [Fact]
    public async Task 库类型不支持时返回Unhealthy而不是抛异常()
    {
        var options = new DatabaseOptions
        {
            MasterConnectionString = "server=x;database=viv_test",
            DatabaseSource = (DatabaseSourceType)99
        };
        var check = new DatabaseHealthCheck(Microsoft.Extensions.Options.Options.Create(options));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.NotNull(result.Exception);
    }

    [Fact]
    public async Task RabbitMQ探不动时返回Unhealthy而不是抛异常()
    {
        // 127.0.0.1:1 上没有 broker，连接会被立刻拒绝 —— 不依赖网络，也不等 3 秒超时
        var options = new NanaOptions
        {
            RabbitMq = new RabbitMqOptions
            {
                Host = "127.0.0.1",
                Port = 1,
                UserName = "guest",
                Password = "guest",
                VirtualHost = "/"
            }
        };
        var check = new RabbitMqHealthCheck(options);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("RabbitMQ 不可达", result.Description);
        Assert.NotNull(result.Exception);
    }

    [Fact]
    public async Task Pulsar探不动时返回Unhealthy而不是抛异常()
    {
        var options = new NanaOptions
        {
            Provider = MqProvider.Pulsar,
            Pulsar = new PulsarOptions
            {
                ServiceUrl = "pulsar://127.0.0.1:1",
                Tenant = "public",
                Namespace = "default"
            }
        };
        var check = new PulsarHealthCheck(options);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await check.CheckHealthAsync(new HealthCheckContext(), cts.Token);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("Pulsar 不可达", result.Description);
        Assert.NotNull(result.Exception);
    }
}
