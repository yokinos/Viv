using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Viv.Contracts.Models;
using Viv.Engine.Options;
using Viv.Engine.RateLimit;

namespace Viv.Engine.Tests;

/// <summary>
/// 分布式限流的判定路径。这里不碰真 Redis —— 要验的是「规则怎么匹配、超限怎么判、
/// 认证前后两段怎么分、计数器不可用时怎么降级」，计数本身是 Redis 的事（INCR 的原子性由服务端保证）。
/// </summary>
public class DistributedRateLimitMiddlewareTests
{
    private const string DefaultPath = "/apex/api/account/apexLogin";

    [Fact]
    public async Task 计数未超限时放行()
    {
        var counter = new ScriptedCounter(_ => 1);
        var invoke = Build(Options(permitLimit: 2), counter);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(1, context.Items["next"]);
        Assert.Single(counter.Keys);
    }

    [Fact]
    public async Task 计数超限时返回429且不转发()
    {
        var counter = new ScriptedCounter(_ => 3);
        var invoke = Build(Options(permitLimit: 2), counter);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.False(context.Items.ContainsKey("next"));
        // 客户端要知道多久之后再来，否则只能瞎重试
        Assert.False(string.IsNullOrEmpty(context.Response.Headers.RetryAfter));
    }

    [Fact]
    public async Task 窗口键里带规则名_维度_客户端标识与时间片()
    {
        var counter = new ScriptedCounter(_ => 1);
        var invoke = Build(Options(permitLimit: 5, window: 10), counter);
        var context = NewContext();

        await invoke(context);

        var key = Assert.Single(counter.Keys);
        Assert.StartsWith("viv:rl:default:ip:10.1.2.3:", key);
        Assert.True(counter.LastTtl >= TimeSpan.FromSeconds(20));
        // 键里带规则名：改阈值不换键，改规则名才是新配额
    }

    [Fact]
    public async Task 计数器不可用时退回本机限流而不是全放行()
    {
        // 计数器永远不可用；配额 1 次，所以第二次必须被拦
        var counter = new ScriptedCounter(_ => null);
        var invoke = Build(Options(permitLimit: 1), counter);

        var contextOne = NewContext();
        await invoke(contextOne);
        Assert.Equal(StatusCodes.Status200OK, contextOne.Response.StatusCode);

        var contextTwo = NewContext();
        await invoke(contextTwo);
        Assert.Equal(StatusCodes.Status429TooManyRequests, contextTwo.Response.StatusCode);
    }

    [Fact]
    public async Task 默认规则配额为零表示不限流_不碰计数器()
    {
        var counter = new ScriptedCounter(_ => 999);
        var invoke = Build(Options(permitLimit: 0), counter);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(1, context.Items["next"]);
        Assert.Empty(counter.Keys);
    }

    [Fact]
    public async Task 命中接口规则时默认规则与具名规则各计各的并叠加判定()
    {
        var counter = new ScriptedCounter(key => key.Contains(":login-ip:") ? 2 : 1);
        var invoke = Build(Options(permitLimit: 100, rules:
        [
            new VivRateLimitRule
            {
                Name = "login-ip",
                Path = "/api/account/apexLogin",
                Methods = ["POST"],
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 60
            }
        ]), counter);
        var context = NewContext(method: "POST");

        await invoke(context);

        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        // 默认规则没有因为配了接口规则被替换掉：两条规则都记了数
        Assert.Equal(2, counter.Keys.Count);
        Assert.Contains(counter.Keys, k => k.StartsWith("viv:rl:default:ip:"));
        Assert.Contains(counter.Keys, k => k.StartsWith("viv:rl:login-ip:ip:"));
        // 拒因来自 60 秒窗口的规则，不是默认的 10 秒
        Assert.Equal("60", context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task 路径模式支持通配与占位符_匹配段不参与计数键()
    {
        var counter = new ScriptedCounter(_ => 1);
        var invoke = Build(Options(permitLimit: 100, rules:
        [
            new VivRateLimitRule
            {
                Name = "user-profile",
                Path = "/api/user/{id}/profile",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 10,
                Window = 30
            }
        ]), counter);

        await invoke(NewContext(path: "/apex/api/user/123/profile"));
        await invoke(NewContext(path: "/apex/api/user/456/profile"));

        var namedKeys = counter.Keys.Where(k => k.Contains(":user-profile:")).ToList();
        Assert.Equal(2, namedKeys.Count);
        // 两个不同 id 落在同一份额度里（否则每个 id 各一份配额，等于没限）
        Assert.Equal(BaseKey(namedKeys[0]), BaseKey(namedKeys[1]));
        Assert.DoesNotContain("/api", namedKeys[0]);
    }

    [Fact]
    public async Task 路径不匹配_服务不匹配_方法不匹配时具名规则不生效()
    {
        var rules = new[]
        {
            new VivRateLimitRule
            {
                Name = "only-login",
                Path = "/api/account/apexLogin",
                Methods = ["POST"],
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 60
            },
            new VivRateLimitRule
            {
                Name = "only-herta",
                Service = "herta",
                Path = "/api/chat/**",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 60
            }
        };

        // 路径不匹配
        var counterOne = new ScriptedCounter(_ => 1);
        var invokeOne = Build(Options(permitLimit: 100, rules: rules.ToList()), counterOne);
        await invokeOne(NewContext(path: "/apex/api/other"));
        Assert.Single(counterOne.Keys);
        Assert.All(counterOne.Keys, k => Assert.StartsWith("viv:rl:default:", k));

        // 方法不匹配
        var counterTwo = new ScriptedCounter(_ => 1);
        var invokeTwo = Build(Options(permitLimit: 100, rules: rules.ToList()), counterTwo);
        await invokeTwo(NewContext(path: DefaultPath, method: "GET"));
        Assert.Single(counterTwo.Keys);

        // 服务不匹配（apex 上的 /api/chat/** 不该吃 herta 的规则）
        var counterThree = new ScriptedCounter(_ => 1);
        var invokeThree = Build(Options(permitLimit: 100, rules: rules.ToList()), counterThree);
        await invokeThree(NewContext(path: "/apex/api/chat/send"));
        Assert.Single(counterThree.Keys);
    }

    [Fact]
    public async Task 文档路径不被接口规则匹配_只吃默认规则()
    {
        var counter = new ScriptedCounter(_ => 1);
        var invoke = Build(Options(permitLimit: 100, rules:
        [
            new VivRateLimitRule
            {
                Name = "all-api",
                Path = "/api/**",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 60
            }
        ]), counter);

        await invoke(NewContext(path: "/docs/apex/scalar/"));

        var key = Assert.Single(counter.Keys);
        Assert.StartsWith("viv:rl:default:", key);
    }

    [Fact]
    public async Task 用户维度只在认证后生效_匿名请求跳过该规则()
    {
        var rule = new VivRateLimitRule
        {
            Name = "chat-send-user",
            Service = "herta",
            Path = "/api/chat/send",
            Dimension = VivRateLimitDimension.User,
            PermitLimit = 1,
            Window = 60
        };

        // 认证前那一段：user 规则属于认证后，不跑
        var preCounter = new ScriptedCounter(_ => 99);
        var preInvoke = Build(Options(permitLimit: 100, rules: [rule]), preCounter, RateLimitStage.PreAuth);
        await preInvoke(NewContext(path: "/herta/api/chat/send", authenticated: true));
        Assert.DoesNotContain(preCounter.Keys, k => k.Contains(":chat-send-user:"));

        // 认证后但匿名：拿不到用户，跳过该规则而不是拒绝
        var anonCounter = new ScriptedCounter(_ => 99);
        var anonInvoke = Build(Options(permitLimit: 100, rules: [rule]), anonCounter, RateLimitStage.PostAuth);
        var anonContext = NewContext(path: "/herta/api/chat/send");
        await anonInvoke(anonContext);
        Assert.Equal(StatusCodes.Status200OK, anonContext.Response.StatusCode);
        Assert.DoesNotContain(anonCounter.Keys, k => k.Contains(":chat-send-user:"));

        // 认证后且带身份：按用户计数
        var authCounter = new ScriptedCounter(_ => 2);
        var authInvoke = Build(Options(permitLimit: 100, rules: [rule]), authCounter, RateLimitStage.PostAuth);
        var authContext = NewContext(path: "/herta/api/chat/send", authenticated: true, userId: "u-100");
        await authInvoke(authContext);
        Assert.Equal(StatusCodes.Status429TooManyRequests, authContext.Response.StatusCode);
        Assert.Contains(authCounter.Keys, k => k.StartsWith("viv:rl:chat-send-user:user:u-100:"));
    }

    [Fact]
    public async Task 多规则同时超限时RetryAfter取最长窗口()
    {
        var counter = new ScriptedCounter(_ => 99);
        var invoke = Build(Options(permitLimit: 100, window: 10, rules:
        [
            new VivRateLimitRule
            {
                Name = "short-window",
                Path = "/api/account/apexLogin",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 5
            },
            new VivRateLimitRule
            {
                Name = "long-window",
                Path = "/api/account/apexLogin",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 1,
                Window = 60
            }
        ]), counter);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("60", context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public void 规则名非法或重复时忽略并给出原因()
    {
        var ruleSet = RateLimitRuleSet.Compile(new VivRateLimitOptions
        {
            Rules =
            [
                new VivRateLimitRule { Name = "ok-rule", PermitLimit = 1 },
                new VivRateLimitRule { Name = "bad name!", PermitLimit = 1 },
                new VivRateLimitRule { Name = "OK-RULE", PermitLimit = 1 },
                new VivRateLimitRule { Name = "default", PermitLimit = 1 }
            ]
        });

        Assert.Equal(3, ruleSet.Errors.Count);
        var target = new RateLimitTarget("apex", "/api/account/apexLogin", "GET");
        var matched = ruleSet.Match(RateLimitStage.PreAuth, in target);
        // 只剩默认规则 + 合法的 ok-rule，三条非法/重名的都被剔掉了
        Assert.Equal(["default", "ok-rule"], matched.Select(r => r.Name));
    }

    private static VivRateLimitOptions Options(int permitLimit, List<VivRateLimitRule>? rules = null, int window = 10)
        => new()
        {
            DefaultRule = new VivRateLimitRule
            {
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = permitLimit,
                Window = window,
                // 兜底路径上不排队：排队会让「第二次必被拦」的断言变成等一个窗口
                QueueLimit = 0
            },
            Rules = rules ?? []
        };

    private static Func<HttpContext, Task> Build(
        VivRateLimitOptions options,
        IRateLimitCounter counter,
        RateLimitStage stage = RateLimitStage.PreAuth)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var monitor = new StaticOptionsMonitor<VivRateLimitOptions>(options);
        var ruleSetProvider = new RateLimitRuleSetProvider(monitor, services);

        var middleware = new DistributedRateLimitMiddleware(
            next: ctx =>
            {
                ctx.Items["next"] = (ctx.Items.TryGetValue("next", out var n) ? (int)n! : 0) + 1;
                return Task.CompletedTask;
            },
            ruleSetProvider,
            counter,
            services,
            stage);

        return middleware.InvokeAsync;
    }

    private static HttpContext NewContext(
        string path = DefaultPath,
        string method = "GET",
        bool authenticated = false,
        string userId = "u-100")
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };

        context.Request.Path = path;
        context.Request.Method = method;
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
        context.Response.Body = new MemoryStream();

        if (authenticated)
        {
            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(VivClaimTypes.AppId, "app-9"),
                new Claim(VivClaimTypes.SubjectId, "tenant-3")
            ], authenticationType: "Test");
            context.User = new ClaimsPrincipal(identity);
        }

        return context;
    }

    /// <summary>去掉末尾的窗口时间片，比较「同一份计数」用</summary>
    private static string BaseKey(string key) => key[..key.LastIndexOf(':')];

    /// <summary>按 key 决定返回值；返回 null 可以模拟「Redis 一直不可用」</summary>
    private sealed class ScriptedCounter : IRateLimitCounter
    {
        private readonly Func<string, long?> _value;
        private readonly List<string> _keys = [];

        public ScriptedCounter(Func<string, long?> value)
        {
            _value = value;
        }

        public IReadOnlyList<string> Keys
        {
            get
            {
                lock (_keys)
                {
                    return _keys.ToList();
                }
            }
        }

        public TimeSpan LastTtl { get; private set; }

        public Task<long?> TryIncrementAsync(string key, TimeSpan ttl, CancellationToken cancellationToken = default)
        {
            lock (_keys)
            {
                _keys.Add(key);
                LastTtl = ttl;
            }

            return Task.FromResult(_value(key));
        }
    }

    private sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T>
    {
        public StaticOptionsMonitor(T value)
        {
            CurrentValue = value;
        }

        public T CurrentValue { get; }

        public T Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
