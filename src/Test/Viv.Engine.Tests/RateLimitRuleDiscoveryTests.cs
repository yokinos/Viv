using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Viv.Engine.Gateway.Options;
using Viv.Engine.Gateway.RateLimit;
using Viv.Engine.Hosting.Options;
using Viv.Engine.Hosting.RateLimit;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

namespace Viv.Engine.Tests;

/// <summary>
/// 网关轮询子服务限流清单：按来源短名盖章、多副本取最新、失败沿用上次快照。
/// </summary>
public class RateLimitRuleDiscoveryTests
{
    private static readonly RateLimitTarget HertaChatSend = new("herta", "/api/chat/send", "POST");

    [Fact]
    public async Task 拉取清单后按服务短名盖章_多副本取生成时刻最新的()
    {
        var provider = NewProvider();
        var oldManifest = Manifest(1000, permitLimit: 99);
        var newManifest = Manifest(2000, permitLimit: 5);

        var handler = new StubHandler(request =>
            request.RequestUri!.Host == "old.test" ? JsonResponse(oldManifest) : JsonResponse(newManifest));

        var clusters = new List<ClusterConfig>
        {
            Cluster("cluster-herta", "http://old.test", "http://new.test")
        };

        var service = NewService(clusters, handler, provider);
        await service.PollOnceAsync(CancellationToken.None);

        var matched = provider.Current.Match(RateLimitStage.PostAuth, in HertaChatSend);
        var rule = Assert.Single(matched, r => r.Name == "herta-chat-send");
        Assert.Equal(5, rule.PermitLimit); // 取生成时刻最新的副本，不是先返回的那个
        Assert.Equal("herta", rule.Service);
    }

    [Fact]
    public async Task 某服务拉取失败时沿用上次拉到的规则_不影响其它服务()
    {
        var provider = NewProvider();
        var hertaManifest = Manifest(1000, permitLimit: 5);
        var apexManifest = new VivRateLimitManifest
        {
            GeneratedAtUnixMs = 1000,
            Rules =
            [
                new VivRateLimitRule
                {
                    Name = "login-ip",
                    Path = "/api/account/login",
                    Dimension = VivRateLimitDimension.Ip,
                    PermitLimit = 10,
                    Window = 60
                }
            ]
        };

        var hertaFailing = false;
        var handler = new StubHandler(request =>
        {
            var host = request.RequestUri!.Host;
            if (host == "herta.test")
            {
                return hertaFailing
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : JsonResponse(hertaManifest);
            }

            return JsonResponse(apexManifest);
        });

        var clusters = new List<ClusterConfig>
        {
            Cluster("cluster-herta", "http://herta.test"),
            Cluster("cluster-apex", "http://apex.test")
        };

        var service = NewService(clusters, handler, provider);
        await service.PollOnceAsync(CancellationToken.None);

        Assert.Contains(provider.Current.Match(RateLimitStage.PostAuth, in HertaChatSend), r => r.Name == "herta-chat-send");

        // herta 挂了：不上抛、不立刻清空，沿用上次规则；apex 照常
        hertaFailing = true;
        await service.PollOnceAsync(CancellationToken.None);

        var matched = provider.Current.Match(RateLimitStage.PostAuth, in HertaChatSend);
        Assert.Contains(matched, r => r.Name == "herta-chat-send" && r.PermitLimit == 5);

        var apexTarget = new RateLimitTarget("apex", "/api/account/login", "POST");
        Assert.Contains(provider.Current.Match(RateLimitStage.PreAuth, in apexTarget), r => r.Name == "apex-login-ip");
    }

    [Fact]
    public async Task 从未拉取成功时不产生规则也不抛异常()
    {
        var provider = NewProvider();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var service = NewService([Cluster("cluster-herta", "http://herta.test")], handler, provider);

        await service.PollOnceAsync(CancellationToken.None);

        var matched = provider.Current.Match(RateLimitStage.PostAuth, in HertaChatSend);
        Assert.DoesNotContain(matched, r => r.Name.StartsWith("herta-", StringComparison.Ordinal));
    }

    private static VivRateLimitManifest Manifest(long generatedAtUnixMs, int permitLimit)
        => new()
        {
            GeneratedAtUnixMs = generatedAtUnixMs,
            Rules =
            [
                new VivRateLimitRule
                {
                    Name = "chat-send",
                    Path = "/api/chat/send",
                    Methods = ["POST"],
                    Dimension = VivRateLimitDimension.User,
                    PermitLimit = permitLimit,
                    Window = 60
                }
            ]
        };

    private static RateLimitRuleSetProvider NewProvider()
    {
        var options = new VivRateLimitOptions
        {
            DefaultRule = new VivRateLimitRule { PermitLimit = 0 }
        };
        return new RateLimitRuleSetProvider(
            new StaticOptionsMonitor<VivRateLimitOptions>(options),
            new ServiceCollection().BuildServiceProvider());
    }

    private static RateLimitRuleDiscoveryService NewService(
        IReadOnlyList<ClusterConfig> clusters,
        HttpMessageHandler handler,
        RateLimitRuleSetProvider provider)
        => new(
            new InMemoryConfigProvider([], clusters),
            new SingleClientFactory(handler),
            provider,
            Microsoft.Extensions.Options.Options.Create(new VivGatewayOptions()),
            new ServiceCollection().BuildServiceProvider());

    private static ClusterConfig Cluster(string clusterId, params string[] addresses)
    {
        var destinations = new Dictionary<string, DestinationConfig>();
        for (var i = 0; i < addresses.Length; i++)
        {
            destinations[$"d{i + 1}"] = new DestinationConfig { Address = addresses[i] };
        }

        return new ClusterConfig { ClusterId = clusterId, Destinations = destinations };
    }

    private static HttpResponseMessage JsonResponse(VivRateLimitManifest manifest)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(manifest, VivRateLimitManifestJson.Options),
                Encoding.UTF8,
                "application/json")
        };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_responder(request));
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public SingleClientFactory(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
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
