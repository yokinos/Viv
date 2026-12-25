using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Viv.Fakes;
using Viv.Nana.Abstractions;
using Viv.Skirk.Outbox.Core;
using Viv.Skirk.Outbox.Options;

namespace Viv.Skirk.Tests;

/// <summary>
/// 后台宿主那一层：循环、睡眠、吞异常。
/// 只测一件真正要命的事 —— <b>投递轮次的异常绝不能逃出去</b>。
/// 后台服务里逃出去的异常在 .NET 6+ 会直接停掉整个宿主：MQ 抖一下整个业务进程跟着死。
/// </summary>
public class OutboxDispatcherTests
{
    private static async Task<bool> WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return true;
            await Task.Delay(10);
        }

        return condition();
    }

    private static (OutboxDispatcher Dispatcher, ServiceProvider Provider) Build(
        StubOutboxRepository repo,
        RecordingEventPublisher publisher,
        RecordingLogger logger,
        TimeProvider? time = null,
        OutboxSignal? signal = null,
        int pollSeconds = 1)
    {
        var services = new ServiceCollection();
        services.AddScoped<IOutboxRepository>(_ => repo);
        services.AddScoped<IVivEventPublisher>(_ => publisher);
        var provider = services.BuildServiceProvider();

        var dispatcher = new OutboxDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new OutboxEnvelopeSenderFactory(),
            logger,
            // 必须全限定：本测试的命名空间嵌在 Viv.Outbox 下，裸写 Options 会被解析成 Viv.Outbox.Options
            Microsoft.Extensions.Options.Options.Create(new OutboxOptions { PollIntervalSeconds = pollSeconds }),
            time,
            signal);

        return (dispatcher, provider);
    }

    [Fact]
    public async Task 后台循环_轮询间隔由注入时钟驱动()
    {
        // 轮询延时以前挂在真实时钟上，测「隔一个间隔再跑一轮」只能真等 1 秒；
        // 现在挂在假时钟上，Advance 一推就继续。
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var repo = new StubOutboxRepository();
        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), new RecordingLogger(), time);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.ReleaseExpiredCalls >= 1, TimeSpan.FromSeconds(10)),
                "首轮没有跑起来");

            var firstRound = repo.ReleaseExpiredCalls;

            // 反复推进：延时的定时器要等循环跑到 Task.Delay 才注册，推早了这一次就白推
            var advanced = false;
            for (var i = 0; i < 200 && !advanced; i++)
            {
                time.Advance(TimeSpan.FromSeconds(1));
                advanced = await WaitForAsync(() => repo.ReleaseExpiredCalls > firstRound, TimeSpan.FromMilliseconds(100));
            }

            Assert.True(advanced, "推进时钟后没有跑下一轮");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task 轮次异常被吞掉_不拖垮宿主机()
    {
        var repo = new StubOutboxRepository { ClaimException = new Exception("认领炸了") };
        var logger = new RecordingLogger();
        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), logger);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => logger.Errors.Any(x => x.Contains("已吞掉")), TimeSpan.FromSeconds(10)),
                "投递轮次的异常没有被吞掉并记日志");

            // 一轮炸了之后必须还活着继续跑 —— 这才叫「吞掉」
            var callsAfterFirstError = repo.ReleaseExpiredCalls;
            Assert.True(
                await WaitForAsync(() => repo.ReleaseExpiredCalls > callsAfterFirstError, TimeSpan.FromSeconds(10)),
                "一轮异常之后调度器没有再跑下一轮");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task 正常投递_记一条本轮投递数()
    {
        var repo = new StubOutboxRepository();
        var logger = new RecordingLogger();

        var message = new VivOutboxMessage
        {
            Id = 1,
            MessageId = 10,
            EventType = typeof(OutboxTestEvent).FullName!,
            Payload = TestPayload.For(new OutboxTestEvent { Payload = "p" }, 10),
            Status = OutboxStatus.Processing,
            OccurredAt = DateTime.UtcNow,
            NextRetryAt = DateTime.UtcNow,
        };
        repo.ClaimScript.Enqueue(new List<VivOutboxMessage> { message });

        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), logger);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.Sent.Count == 1, TimeSpan.FromSeconds(10)),
                "消息没有被投递出去");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }

        Assert.Contains(logger.Infos, x => x.Contains("本轮投递 1 条"));
    }

    [Fact]
    public async Task 启动_先建表再进循环()
    {
        var repo = new StubOutboxRepository();
        var logger = new RecordingLogger();
        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), logger);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.EnsureTableCalls >= 1, TimeSpan.FromSeconds(10)),
                "投递器启动时没有建表");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task 启动建表失败_隔一轮再试_成功后继续投递()
    {
        var repo = new StubOutboxRepository { EnsureTableFailTimes = 1 };
        var logger = new RecordingLogger();
        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), logger);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.EnsureTableCalls >= 2 && repo.ReleaseExpiredCalls >= 1, TimeSpan.FromSeconds(10)),
                "建表失败之后投递器没有再试");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }

        Assert.Contains(logger.Errors, x => x.Contains("稍后重试"));
    }

    [Fact]
    public async Task 提交后收到信号_不必等满兜底间隔就进下一轮()
    {
        // 兜底间隔给到一小时：第二轮还能跑起来，就只可能是被信号叫醒的。
        // 这一条钉的是「入队提交 → 立刻投递」这条快路径真的接上了 ——
        // 接不上不会报错，只会表现为「有时候莫名慢 5 秒」，最难查。
        var signal = new OutboxSignal();
        var repo = new StubOutboxRepository();
        var (dispatcher, provider) = Build(
            repo, new RecordingEventPublisher(), new RecordingLogger(), signal: signal, pollSeconds: 3600);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.ReleaseExpiredCalls >= 1, TimeSpan.FromSeconds(10)),
                "首轮没有跑起来");

            var firstRound = repo.ReleaseExpiredCalls;
            signal.Notify();

            Assert.True(
                await WaitForAsync(() => repo.ReleaseExpiredCalls > firstRound, TimeSpan.FromSeconds(5)),
                "发出唤醒信号后投递器没有立刻进下一轮");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task 没有信号源_仍然按兜底间隔继续跑()
    {
        // signal 传 null（直建投递器、没有容器的那种场景）时不能变成忙等，
        // 也不能就此停住 —— 它退化成「永不来信号」的纯等待
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var repo = new StubOutboxRepository();
        var (dispatcher, provider) = Build(repo, new RecordingEventPublisher(), new RecordingLogger(), time);

        try
        {
            await dispatcher.StartAsync(CancellationToken.None);

            Assert.True(
                await WaitForAsync(() => repo.ReleaseExpiredCalls >= 1, TimeSpan.FromSeconds(10)),
                "首轮没有跑起来");

            var firstRound = repo.ReleaseExpiredCalls;

            var advanced = false;
            for (var i = 0; i < 200 && !advanced; i++)
            {
                time.Advance(TimeSpan.FromSeconds(1));
                advanced = await WaitForAsync(() => repo.ReleaseExpiredCalls > firstRound, TimeSpan.FromMilliseconds(100));
            }

            Assert.True(advanced, "没有信号源时投递器停住了");
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
            await provider.DisposeAsync();
        }
    }
}
