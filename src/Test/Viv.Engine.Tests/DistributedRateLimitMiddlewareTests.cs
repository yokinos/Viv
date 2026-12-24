using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Viv.Contracts.Abstractions.Models;
using Viv.Engine.Gateway.Options;
using Viv.Engine.Gateway.RateLimit;
using Viv.Engine.Hosting.Options;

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

    [Fact]
    public async Task 自定义维度由网关注册的取值器提供分区值()
    {
        var rule = new VivRateLimitRule
        {
            Name = "chat-device",
            Service = "herta",
            Path = "/api/chat/send",
            Dimension = VivRateLimitDimension.Custom,
            CustomDimension = "device",
            PermitLimit = 1,
            Window = 60
        };
        IVivRateLimitDimensionProvider[] providers = [new HeaderDimensionProvider("device", "X-Device-Id")];

        // 带设备头：认证后段取出值并计数
        var counter = new ScriptedCounter(_ => 2);
        var invoke = Build(Options(permitLimit: 0, rules: [rule]), counter, RateLimitStage.PostAuth, providers);
        var context = NewContext(path: "/herta/api/chat/send");
        context.Request.Headers["X-Device-Id"] = "dev-42";
        await invoke(context);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        var key = Assert.Single(counter.Keys);
        Assert.StartsWith("viv:rl:chat-device:custom:dev-42:", key);

        // 没带设备头：取值器返回 null → 跳过该规则，不计数也不拒绝
        var skipCounter = new ScriptedCounter(_ => 99);
        var skipInvoke = Build(Options(permitLimit: 0, rules: [rule]), skipCounter, RateLimitStage.PostAuth, providers);
        var skipContext = NewContext(path: "/herta/api/chat/send");
        await skipInvoke(skipContext);
        Assert.Equal(StatusCodes.Status200OK, skipContext.Response.StatusCode);
        Assert.Empty(skipCounter.Keys);

        // 取值器抛异常：按取不到值处理，不把请求变成 500
        var throwingCounter = new ScriptedCounter(_ => 99);
        var throwingInvoke = Build(Options(permitLimit: 0, rules: [rule]), throwingCounter, RateLimitStage.PostAuth,
            [new ThrowingDimensionProvider()]);
        var throwingContext = NewContext(path: "/herta/api/chat/send");
        await throwingInvoke(throwingContext);
        Assert.Equal(StatusCodes.Status200OK, throwingContext.Response.StatusCode);
        Assert.Empty(throwingCounter.Keys);
    }

    [Fact]
    public void 自定义维度未注册实现或配置不完整时编译期报错并忽略规则()
    {
        var options = new VivRateLimitOptions
        {
            DefaultRule = new VivRateLimitRule { PermitLimit = 0 },
            Rules =
            [
                new VivRateLimitRule
                {
                    Name = "missing-impl",
                    Path = "/api/x",
                    Dimension = VivRateLimitDimension.Custom,
                    CustomDimension = "device",
                    PermitLimit = 5
                },
                new VivRateLimitRule
                {
                    Name = "no-dim",
                    Path = "/api/y",
                    Dimension = VivRateLimitDimension.Custom,
                    PermitLimit = 5
                },
                new VivRateLimitRule
                {
                    Name = "wrong-dim",
                    Path = "/api/z",
                    Dimension = VivRateLimitDimension.Ip,
                    CustomDimension = "device",
                    PermitLimit = 5
                }
            ]
        };

        var ruleSet = RateLimitRuleSet.Compile(
            options,
            discovered: null,
            knownCustomDimensions: new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        Assert.Equal(3, ruleSet.Errors.Count);
        Assert.Contains(ruleSet.Errors, e => e.Contains("未注册的自定义维度实现"));
        Assert.Contains(ruleSet.Errors, e => e.Contains("没配 CustomDimension"));
        Assert.Contains(ruleSet.Errors, e => e.Contains("不是 Custom"));

        var target = new RateLimitTarget("herta", "/api/x", "GET");
        var matched = ruleSet.Match(RateLimitStage.PostAuth, in target);
        Assert.DoesNotContain(matched, r => r.Name == "missing-impl");
    }

    [Fact]
    public async Task Ip白名单按精确和网段豁免且不计数()
    {
        var options = Options(permitLimit: 1);
        options.Whitelist = new VivRateLimitWhitelist { Ip = ["10.1.0.0/16", "192.168.1.5"] };
        var counter = new ScriptedCounter(_ => 99);
        var invoke = Build(options, counter);

        // 10.1.2.3 命中 10.1.0.0/16：豁免默认 ip 规则，不计数不拒绝
        var whitelisted = NewContext();
        await invoke(whitelisted);
        Assert.Equal(StatusCodes.Status200OK, whitelisted.Response.StatusCode);
        Assert.Empty(counter.Keys);

        // 网段外：不豁免 → 超限 429
        var outside = NewContext(ip: "10.2.0.1");
        await invoke(outside);
        Assert.Equal(StatusCodes.Status429TooManyRequests, outside.Response.StatusCode);
        Assert.Single(counter.Keys);

        // IPv4-mapped IPv6 地址同样能匹配 IPv4 白名单
        var mapped = NewContext(ip: "::ffff:192.168.1.5");
        await invoke(mapped);
        Assert.Equal(StatusCodes.Status200OK, mapped.Response.StatusCode);
        Assert.Single(counter.Keys);
    }

    [Fact]
    public async Task 白名单只豁免同维度规则_不跨维度生效()
    {
        var userRule = new VivRateLimitRule
        {
            Name = "chat-send-user",
            Service = "herta",
            Path = "/api/chat/send",
            Dimension = VivRateLimitDimension.User,
            PermitLimit = 1,
            Window = 60
        };

        // 用户白名单豁免 user 规则，但认证前的默认 ip 规则照常计数（两段都要跑，模拟网关真实管道）
        var userWhitelistOptions = Options(permitLimit: 100, rules: [userRule]);
        userWhitelistOptions.Whitelist = new VivRateLimitWhitelist { UserId = ["u-100"] };
        var userCounter = new ScriptedCounter(_ => 1);
        var userPreInvoke = Build(userWhitelistOptions, userCounter, RateLimitStage.PreAuth);
        var userPostInvoke = Build(userWhitelistOptions, userCounter, RateLimitStage.PostAuth);
        var userContext = NewContext(path: "/herta/api/chat/send", authenticated: true, userId: "u-100");
        await userPreInvoke(userContext);
        await userPostInvoke(userContext);
        Assert.Equal(StatusCodes.Status200OK, userContext.Response.StatusCode);
        var defaultKey = Assert.Single(userCounter.Keys);
        Assert.StartsWith("viv:rl:default:ip:", defaultKey);

        // IP 白名单不豁免 user 规则：认证前 ip 规则被豁免，认证后 user 规则照常计数并拦下
        var ipWhitelistOptions = Options(permitLimit: 100, rules: [userRule]);
        ipWhitelistOptions.Whitelist = new VivRateLimitWhitelist { Ip = ["10.1.2.3"] };
        var ipCounter = new ScriptedCounter(_ => 2);
        var ipPreInvoke = Build(ipWhitelistOptions, ipCounter, RateLimitStage.PreAuth);
        var ipPostInvoke = Build(ipWhitelistOptions, ipCounter, RateLimitStage.PostAuth);
        var ipContext = NewContext(path: "/herta/api/chat/send", authenticated: true, userId: "u-200");
        await ipPreInvoke(ipContext);
        await ipPostInvoke(ipContext);
        Assert.Equal(StatusCodes.Status429TooManyRequests, ipContext.Response.StatusCode);
        var ipKey = Assert.Single(ipCounter.Keys);
        Assert.StartsWith("viv:rl:chat-send-user:user:u-200:", ipKey);
    }

    [Fact]
    public async Task AppId与Tenant白名单豁免各自维度规则()
    {
        var extraRules = new List<VivRateLimitRule>
        {
            new()
            {
                Name = "chat-app",
                Service = "herta",
                Path = "/api/chat/send",
                Dimension = VivRateLimitDimension.AppId,
                PermitLimit = 1,
                Window = 60
            },
            new()
            {
                Name = "chat-tenant",
                Service = "herta",
                Path = "/api/chat/send",
                Dimension = VivRateLimitDimension.Tenant,
                PermitLimit = 1,
                Window = 60
            }
        };

        var options = Options(permitLimit: 0, rules: extraRules);
        options.Whitelist = new VivRateLimitWhitelist { AppId = ["app-9"], Tenant = ["tenant-3"] };
        var counter = new ScriptedCounter(_ => 99);
        var invoke = Build(options, counter, RateLimitStage.PostAuth);
        var context = NewContext(path: "/herta/api/chat/send", authenticated: true);

        await invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Empty(counter.Keys);
    }

    [Fact]
    public void 白名单非法条目报错忽略_合法条目仍生效()
    {
        var options = Options(permitLimit: 1);
        options.Whitelist = new VivRateLimitWhitelist
        {
            Ip = ["not-an-ip", "10.0.0.0/99", "10.0.0.1"],
            AppId = [""]
        };

        var ruleSet = RateLimitRuleSet.Compile(options);

        Assert.Contains(ruleSet.Errors, e => e.Contains("not-an-ip"));
        Assert.Contains(ruleSet.Errors, e => e.Contains("10.0.0.0/99"));
        Assert.Contains(ruleSet.Errors, e => e.Contains("AppId 白名单里有空条目"));
        Assert.True(ruleSet.IsWhitelisted(VivRateLimitDimension.Ip, "10.0.0.1"));
        Assert.False(ruleSet.IsWhitelisted(VivRateLimitDimension.Ip, "10.0.0.2"));
        Assert.False(ruleSet.IsWhitelisted(VivRateLimitDimension.Ip, "not-an-ip"));
    }

    [Fact]
    public async Task 自定义判定放行时继续转发_拒绝时429并短路后续实现()
    {
        var allowedGate = new StubGate("allow", (_, _) => ValueTask.FromResult(VivRateLimitVerdict.Allow));
        var invoke = Build(Options(permitLimit: 100), new ScriptedCounter(_ => 1), RateLimitStage.PostAuth, gates: [allowedGate]);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(1, context.Items["next"]);
        Assert.Equal(1, allowedGate.Calls);

        // 拒绝：429 + Retry-After，后面的实现不再调用，也不转发
        var firstGate = new StubGate("first", (_, _) => ValueTask.FromResult(VivRateLimitVerdict.Deny(7)));
        var laterGate = new StubGate("later", (_, _) => ValueTask.FromResult(VivRateLimitVerdict.Allow));
        var denyInvoke = Build(Options(permitLimit: 100), new ScriptedCounter(_ => 1), RateLimitStage.PostAuth,
            gates: [firstGate, laterGate]);
        var denyContext = NewContext();

        await denyInvoke(denyContext);

        Assert.Equal(StatusCodes.Status429TooManyRequests, denyContext.Response.StatusCode);
        Assert.False(denyContext.Items.ContainsKey("next"));
        Assert.Equal("7", denyContext.Response.Headers.RetryAfter.ToString());
        Assert.Equal(1, firstGate.Calls);
        Assert.Equal(0, laterGate.Calls);
    }

    [Fact]
    public async Task 自定义判定只在认证后阶段调用()
    {
        var gate = new StubGate("deny", (_, _) => ValueTask.FromResult(VivRateLimitVerdict.Deny()));
        var invoke = Build(Options(permitLimit: 100), new ScriptedCounter(_ => 1), RateLimitStage.PreAuth, gates: [gate]);
        var context = NewContext();

        await invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(0, gate.Calls);
    }

    [Fact]
    public async Task 自定义判定抛异常或超时按放行处理()
    {
        var throwingGate = new StubGate("throwing", (_, _) => throw new InvalidOperationException("插件故障"));
        var throwingInvoke = Build(Options(permitLimit: 100), new ScriptedCounter(_ => 1), RateLimitStage.PostAuth,
            gates: [throwingGate]);
        var throwingContext = NewContext();

        await throwingInvoke(throwingContext);

        Assert.Equal(StatusCodes.Status200OK, throwingContext.Response.StatusCode);
        Assert.Equal(1, throwingContext.Items["next"]);

        var slowGate = new StubGate("slow", async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return VivRateLimitVerdict.Deny();
        });
        var gatewayOptions = Microsoft.Extensions.Options.Options.Create(new VivGatewayOptions
        {
            RateLimitGateTimeoutMilliseconds = 50
        });
        var slowInvoke = Build(Options(permitLimit: 100), new ScriptedCounter(_ => 1), RateLimitStage.PostAuth,
            gates: [slowGate], gatewayOptions: gatewayOptions);
        var slowContext = NewContext();

        await slowInvoke(slowContext);

        Assert.Equal(StatusCodes.Status200OK, slowContext.Response.StatusCode);
        Assert.Equal(1, slowContext.Items["next"]);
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
        RateLimitStage stage = RateLimitStage.PreAuth,
        IEnumerable<IVivRateLimitDimensionProvider>? customDimensions = null,
        IEnumerable<IVivRateLimitGate>? gates = null,
        IOptions<VivGatewayOptions>? gatewayOptions = null)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var monitor = new StaticOptionsMonitor<VivRateLimitOptions>(options);
        var ruleSetProvider = new RateLimitRuleSetProvider(monitor, services, customDimensions);

        var middleware = new DistributedRateLimitMiddleware(
            next: ctx =>
            {
                ctx.Items["next"] = (ctx.Items.TryGetValue("next", out var n) ? (int)n! : 0) + 1;
                return Task.CompletedTask;
            },
            ruleSetProvider,
            counter,
            services,
            stage,
            gates,
            gatewayOptions);

        return middleware.InvokeAsync;
    }

    private static HttpContext NewContext(
        string path = DefaultPath,
        string method = "GET",
        bool authenticated = false,
        string userId = "u-100",
        string ip = "10.1.2.3")
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };

        context.Request.Path = path;
        context.Request.Method = method;
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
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

    /// <summary>从指定请求头取值的自定义维度（最简单的宿主实现示例）</summary>
    private sealed class HeaderDimensionProvider : IVivRateLimitDimensionProvider
    {
        private readonly string _header;

        public HeaderDimensionProvider(string name, string header)
        {
            Name = name;
            _header = header;
        }

        public string Name { get; }

        public string? ResolveDimensionValue(HttpContext context)
            => context.Request.Headers.TryGetValue(_header, out var value) ? value.ToString() : null;
    }

    private sealed class ThrowingDimensionProvider : IVivRateLimitDimensionProvider
    {
        public string Name => "device";

        public string? ResolveDimensionValue(HttpContext context)
            => throw new InvalidOperationException("取值器故障");
    }

    private sealed class StubGate : IVivRateLimitGate
    {
        private readonly Func<HttpContext, CancellationToken, ValueTask<VivRateLimitVerdict>> _check;

        public StubGate(string name, Func<HttpContext, CancellationToken, ValueTask<VivRateLimitVerdict>> check)
        {
            Name = name;
            _check = check;
        }

        public string Name { get; }

        public int Calls { get; private set; }

        public ValueTask<VivRateLimitVerdict> CheckAsync(HttpContext context, CancellationToken cancellationToken)
        {
            Calls++;
            return _check(context, cancellationToken);
        }
    }
}
