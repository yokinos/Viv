using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Viv.Engine.Gateway.RateLimit;
using Viv.Engine.Http.Options;
using Viv.Engine.Hosting.RateLimit;
using Viv.Engine.Http.RateLimit;

namespace Viv.Engine.Tests;

/// <summary>
/// 子服务声明限流的链路：控制器上的 [VivRateLimit] → 启动扫描出清单 → 网关拉取盖章 → 与本地规则合并编译。
/// </summary>
public class RateLimitManifestTests
{
    [Fact]
    public void 扫描动作上的特性生成清单_路径取端点模板_方法取动作自身()
    {
        var now = DateTimeOffset.FromUnixTimeMilliseconds(1700000000000);
        var endpoints = new[]
        {
            Endpoint<ChatController>(nameof(ChatController.Send), "api/Chat/send", "POST")
        };

        var manifest = VivRateLimitManifestBuilder.Build(endpoints, now);

        Assert.Equal(now.ToUnixTimeMilliseconds(), manifest.GeneratedAtUnixMs);
        var rule = Assert.Single(manifest.Rules);
        Assert.Equal("chat-send-user", rule.Name);
        Assert.Equal("/api/Chat/send", rule.Path);
        Assert.Equal(["POST"], rule.Methods);
        Assert.Equal(VivRateLimitDimension.User, rule.Dimension);
        Assert.Equal(5, rule.PermitLimit);
        Assert.Equal(60, rule.Window);
    }

    [Fact]
    public void 控制器上的特性对每个动作各生成一条_规则名拼动作名_catch_all转成双星()
    {
        var manifest = VivRateLimitManifestBuilder.Build(
        [
            Endpoint<RoomController>(nameof(RoomController.Detail), "api/Room/{id:int}", "GET"),
            Endpoint<RoomController>(nameof(RoomController.Files), "api/Room/{*path}", "GET")
        ], DateTimeOffset.UtcNow);

        Assert.Equal(2, manifest.Rules.Count);

        var detail = Assert.Single(manifest.Rules, r => r.Name == "room-default-detail");
        Assert.Equal("/api/Room/{id:int}", detail.Path);
        Assert.Equal(["GET"], detail.Methods);
        Assert.Equal(20, detail.PermitLimit);

        var files = Assert.Single(manifest.Rules, r => r.Name == "room-default-files");
        Assert.Equal("/api/Room/**", files.Path);
    }

    [Fact]
    public void 省略规则名时自动生成控制器加动作名并带序号()
    {
        var manifest = VivRateLimitManifestBuilder.Build(
        [
            Endpoint<ChatController>(nameof(ChatController.SendAuto), "api/Chat/send-auto", "POST"),
            Endpoint<AutoRoomController>(nameof(AutoRoomController.Detail), "api/AutoRoom/{id}", "GET"),
            Endpoint<MultiAutoController>(nameof(MultiAutoController.Run), "api/MultiAuto/run", "POST")
        ], DateTimeOffset.UtcNow);

        var actionRule = Assert.Single(manifest.Rules, r => r.Name == "chat-sendauto-1");
        Assert.Equal("/api/Chat/send-auto", actionRule.Path);
        Assert.Equal(3, actionRule.PermitLimit);

        // 控制器级特性没给名字：同样是 {controller}-{action}-{序号}
        var controllerRule = Assert.Single(manifest.Rules, r => r.Name == "autoroom-detail-1");
        Assert.Equal("/api/AutoRoom/{id}", controllerRule.Path);
        Assert.Equal(20, controllerRule.PermitLimit);

        // 同一动作多个自动命名特性：按声明顺序从 1 递增
        var first = Assert.Single(manifest.Rules, r => r.Name == "multiauto-run-1");
        var second = Assert.Single(manifest.Rules, r => r.Name == "multiauto-run-2");
        Assert.Equal(3, first.PermitLimit);
        Assert.Equal(5, second.PermitLimit);
    }

    [Fact]
    public void 启动校验_非Api路由或参数不合法直接抛()
    {
        // 非 /api 路由：网关只匹配 /{短名}/api/**，标在别处永远不会生效
        var pathEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<ChatController>(nameof(ChatController.SendAuto), "internal/chat/send", "POST")],
                DateTimeOffset.UtcNow));
        Assert.Contains("只能标在 /api 路由", pathEx.Message);

        // Window <= 0
        var windowEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadConfigController>(nameof(BadConfigController.BadWindow), "api/bad/window", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("Window 必须大于 0", windowEx.Message);

        // QueueLimit < 0
        var queueEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadConfigController>(nameof(BadConfigController.BadQueue), "api/bad/queue", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("QueueLimit 不能小于 0", queueEx.Message);

        // Methods 含空值
        var methodsEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadConfigController>(nameof(BadConfigController.BadMethods), "api/bad/methods", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("Methods 不能包含空值", methodsEx.Message);
    }

    [Fact]
    public void 自定义维度特性生成清单并透传CustomDimension()
    {
        var manifest = VivRateLimitManifestBuilder.Build(
            [Endpoint<CustomController>(nameof(CustomController.Run), "api/Custom/run", "POST")],
            DateTimeOffset.UtcNow);

        var rule = Assert.Single(manifest.Rules);
        Assert.Equal("chat-device", rule.Name);
        Assert.Equal(VivRateLimitDimension.Custom, rule.Dimension);
        Assert.Equal("device", rule.CustomDimension);
    }

    [Fact]
    public void 启动校验_自定义维度配置错误直接抛()
    {
        var missingEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadCustomController>(nameof(BadCustomController.MissingDimension), "api/bad/custom1", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("必须指定 CustomDimension", missingEx.Message);

        var extraEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadCustomController>(nameof(BadCustomController.NonCustomWithDimension), "api/bad/custom2", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("只有 Dimension 为 Custom 时才能指定 CustomDimension", extraEx.Message);

        var badNameEx = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadCustomController>(nameof(BadCustomController.BadDimensionName), "api/bad/custom3", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("CustomDimension 不合法", badNameEx.Message);
    }

    [Fact]
    public void 规则名重复直接抛_启动期暴露()
    {
        var duplicateEndpoints = new[]
        {
            Endpoint<DupController>(nameof(DupController.First), "api/dup/first", "GET"),
            Endpoint<DupController>(nameof(DupController.Second), "api/dup/second", "GET")
        };

        var ex = Assert.Throws<InvalidOperationException>(
            () => VivRateLimitManifestBuilder.Build(duplicateEndpoints, DateTimeOffset.UtcNow));
        Assert.Contains("规则名重复", ex.Message);
    }

    [Fact]
    public void 规则名不合法直接抛()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VivRateLimitManifestBuilder.Build(
                [Endpoint<BadNameController>(nameof(BadNameController.Run), "api/bad", "GET")],
                DateTimeOffset.UtcNow));
        Assert.Contains("规则名不合法", ex.Message);
    }

    [Fact]
    public void 合并编译时本地同名规则覆盖子服务声明的规则_且按服务短名匹配()
    {
        var options = new VivRateLimitOptions
        {
            DefaultRule = new VivRateLimitRule { PermitLimit = 0 },
            Rules =
            [
                new VivRateLimitRule
                {
                    Name = "herta-chat-send",
                    Service = "herta",
                    Path = "/api/chat/send",
                    Dimension = VivRateLimitDimension.Ip,
                    PermitLimit = 99,
                    Window = 60
                }
            ]
        };
        var discovered = new List<VivRateLimitRule>
        {
            new()
            {
                Name = "herta-chat-send",
                Service = "herta",
                Path = "/api/chat/send",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 5,
                Window = 60
            },
            new()
            {
                Name = "apex-login-ip",
                Service = "apex",
                Path = "/api/account/login",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 7,
                Window = 60
            }
        };

        var ruleSet = RateLimitRuleSet.Compile(options, discovered);
        Assert.Empty(ruleSet.Errors);

        var hertaTarget = new RateLimitTarget("herta", "/api/chat/send", "POST");
        var hertaMatched = ruleSet.Match(RateLimitStage.PreAuth, in hertaTarget);
        var hertaRule = Assert.Single(hertaMatched, r => r.Name == "herta-chat-send");
        Assert.Equal(99, hertaRule.PermitLimit); // 本地覆盖生效
        Assert.DoesNotContain(hertaMatched, r => r.Name == "apex-login-ip"); // 别的服务的规则不命中

        var apexTarget = new RateLimitTarget("apex", "/api/account/login", "POST");
        var apexMatched = ruleSet.Match(RateLimitStage.PreAuth, in apexTarget);
        Assert.Contains(apexMatched, r => r.Name == "apex-login-ip" && r.PermitLimit == 7);
    }

    [Fact]
    public void 提供商在发现规则更新后重新编译()
    {
        var monitor = new StaticOptionsMonitor<VivRateLimitOptions>(new VivRateLimitOptions
        {
            DefaultRule = new VivRateLimitRule { PermitLimit = 0 }
        });
        var provider = new RateLimitRuleSetProvider(monitor, new ServiceCollection().BuildServiceProvider());
        var target = new RateLimitTarget("herta", "/api/chat/send", "POST");

        Assert.DoesNotContain(provider.Current.Match(RateLimitStage.PreAuth, in target), r => r.Name == "herta-chat-send");

        provider.UpdateDiscovered(
        [
            new VivRateLimitRule
            {
                Name = "herta-chat-send",
                Service = "herta",
                Path = "/api/chat/send",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 5,
                Window = 60
            }
        ]);

        Assert.Contains(provider.Current.Match(RateLimitStage.PreAuth, in target), r => r.Name == "herta-chat-send");
    }

    [Fact]
    public void 配置绑定异常时沿用上次生效的规则而不是让请求线程抛异常()
    {
        var monitor = new SwitchableOptionsMonitor<VivRateLimitOptions>(new VivRateLimitOptions
        {
            DefaultRule = new VivRateLimitRule { PermitLimit = 0 }
        });
        var provider = new RateLimitRuleSetProvider(monitor, new ServiceCollection().BuildServiceProvider());
        var target = new RateLimitTarget("herta", "/api/chat/send", "POST");

        provider.UpdateDiscovered(
        [
            new VivRateLimitRule
            {
                Name = "herta-chat-send",
                Service = "herta",
                Path = "/api/chat/send",
                Dimension = VivRateLimitDimension.Ip,
                PermitLimit = 5,
                Window = 60
            }
        ]);
        Assert.Contains(provider.Current.Match(RateLimitStage.PreAuth, in target), r => r.Name == "herta-chat-send");

        // 模拟热重载写坏配置（如 Dimension 拼错）后 CurrentValue 抛异常
        monitor.Throw = true;
        Assert.Contains(provider.Current.Match(RateLimitStage.PreAuth, in target), r => r.Name == "herta-chat-send");
    }

    [Fact]
    public void 从未成功绑定过配置时退回内置默认规则而不是不限流()
    {
        var monitor = new SwitchableOptionsMonitor<VivRateLimitOptions>(new VivRateLimitOptions()) { Throw = true };
        var provider = new RateLimitRuleSetProvider(monitor, new ServiceCollection().BuildServiceProvider());
        var target = new RateLimitTarget("apex", "/api/test", "GET");

        var matched = provider.Current.Match(RateLimitStage.PreAuth, in target);

        var defaultRule = Assert.Single(matched, r => r.Name == "default");
        Assert.Equal(100, defaultRule.PermitLimit);
    }

    private static RouteEndpoint Endpoint<TController>(string actionName, string template, string? httpMethod)
    {
        var methodInfo = typeof(TController).GetMethod(actionName)!;
        var descriptor = new ControllerActionDescriptor
        {
            ControllerName = typeof(TController).Name.Replace("Controller", string.Empty).ToLowerInvariant(),
            ActionName = actionName,
            MethodInfo = methodInfo,
            ControllerTypeInfo = typeof(TController).GetTypeInfo()
        };

        var metadata = new List<object> { descriptor };
        if (httpMethod != null)
        {
            metadata.Add(new HttpMethodMetadata([httpMethod]));
        }

        return new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(template),
            0,
            new EndpointMetadataCollection(metadata),
            $"{descriptor.ControllerName}.{actionName}");
    }

    private sealed class ChatController
    {
        [VivRateLimit("chat-send-user", Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
        public void Send()
        {
        }

        [VivRateLimit(PermitLimit = 3, Window = 10)]
        public void SendAuto()
        {
        }
    }

    [VivRateLimit(PermitLimit = 20, Window = 10)]
    private sealed class AutoRoomController
    {
        public void Detail()
        {
        }
    }

    private sealed class MultiAutoController
    {
        [VivRateLimit(PermitLimit = 3, Window = 10)]
        [VivRateLimit(PermitLimit = 5, Window = 60)]
        public void Run()
        {
        }
    }

    private sealed class BadConfigController
    {
        [VivRateLimit(PermitLimit = 1, Window = 0)]
        public void BadWindow()
        {
        }

        [VivRateLimit(PermitLimit = 1, QueueLimit = -1)]
        public void BadQueue()
        {
        }

        [VivRateLimit(PermitLimit = 1, Methods = ["GET", " "])]
        public void BadMethods()
        {
        }
    }

    private sealed class CustomController
    {
        [VivRateLimit("chat-device", Dimension = VivRateLimitDimension.Custom, CustomDimension = "device", PermitLimit = 10, Window = 60)]
        public void Run()
        {
        }
    }

    private sealed class BadCustomController
    {
        [VivRateLimit("no-dim", Dimension = VivRateLimitDimension.Custom)]
        public void MissingDimension()
        {
        }

        [VivRateLimit("wrong-dim", Dimension = VivRateLimitDimension.Ip, CustomDimension = "device")]
        public void NonCustomWithDimension()
        {
        }

        [VivRateLimit("bad-dim", Dimension = VivRateLimitDimension.Custom, CustomDimension = "bad name!")]
        public void BadDimensionName()
        {
        }
    }

    [VivRateLimit("room-default", PermitLimit = 20, Window = 10)]
    private sealed class RoomController
    {
        public void Detail()
        {
        }

        public void Files()
        {
        }
    }

    private sealed class DupController
    {
        [VivRateLimit("same-name", PermitLimit = 1)]
        public void First()
        {
        }

        [VivRateLimit("same-name", PermitLimit = 1)]
        public void Second()
        {
        }
    }

    private sealed class BadNameController
    {
        [VivRateLimit("bad name!", PermitLimit = 1)]
        public void Run()
        {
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

    /// <summary>Throw 置 true 时模拟配置重新绑定失败（如枚举值写错）</summary>
    private sealed class SwitchableOptionsMonitor<T> : IOptionsMonitor<T>
    {
        private readonly T _value;

        public SwitchableOptionsMonitor(T value)
        {
            _value = value;
        }

        public bool Throw { get; set; }

        public T CurrentValue => Throw
            ? throw new InvalidOperationException("模拟配置绑定失败：无法把 'usr' 转换为 VivRateLimitDimension")
            : _value;

        public T Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
