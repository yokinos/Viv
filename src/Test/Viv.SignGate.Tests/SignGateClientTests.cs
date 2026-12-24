using System.Net;
using System.Text;

using Viv.Contracts.Abstractions.Options;
using Viv.Fakes;
using Viv.SignGate.Proxy.Clients;
using Viv.SignGate.Proxy.Contracts;
using Viv.SignGate.Proxy.Options;
using Viv.SignGate.Proxy.Security;

namespace Viv.SignGate.Tests;

public class SignGateClientTests
{
    private const string Secret = "internal-secret-0123456789";
    private const string ServiceName = "viv.apex.api";

    [Fact]
    public async Task 内部签发_带服务签名头并解析令牌结果()
    {
        var handler = new RecordingHandler("""
            {"code":200,"message":"successful","data":{"accessToken":"at","accessTokenExpiresAt":"2026-12-17T10:00:00+00:00","refreshToken":"rt","refreshTokenExpiresAt":"2027-01-16T10:00:00+00:00","sessionId":"sid","provider":"apex","userType":3,"userId":9,"appId":11,"subjectId":22,"userName":"u"}}
            """);
        var client = CreateClient(handler);

        var result = await client.MintAsync(new MintTokenRequest { Provider = "apex", UserId = 9, AppId = 11, SubjectId = 22 });

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("at", result.Data!.AccessToken);
        Assert.Equal("rt", result.Data.RefreshToken);
        Assert.Equal(9, result.Data.UserId);
        Assert.Equal("/api/signgate/token/internal/mint", handler.LastRequest!.RequestUri!.AbsolutePath);

        Assert.True(handler.LastRequest.Headers.TryGetValues("x-viv-servicename", out var names));
        Assert.Equal(ServiceName, Assert.Single(names));
        Assert.True(SignGateInternalAuth.TryAuthenticate(
            name => handler.LastRequest.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null,
            Secret,
            out var caller));
        Assert.Equal(ServiceName, caller);
    }

    [Fact]
    public async Task 刷新与注销_走公共端点且不带内部签名头()
    {
        var refreshHandler = new RecordingHandler("""
            {"code":200,"message":"successful","data":{"accessToken":"at2","accessTokenExpiresAt":"2026-12-17T10:00:00+00:00","refreshToken":"rt2","refreshTokenExpiresAt":"2027-01-16T10:00:00+00:00","sessionId":"sid","provider":"apex","userType":3,"userId":9,"appId":11,"subjectId":22,"userName":"u"}}
            """);
        var client = CreateClient(refreshHandler);

        var refreshed = await client.RefreshAsync("sid.secret");
        Assert.True(refreshed.IsSuccess, refreshed.Error);
        Assert.Equal("/api/signgate/token/refresh", refreshHandler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.False(refreshHandler.LastRequest.Headers.Contains("x-request-token"));
        Assert.Contains("sid.secret", refreshHandler.LastBody);

        var logoutHandler = new RecordingHandler("""{"code":200,"message":"successful","data":null}""");
        var logoutClient = CreateClient(logoutHandler);
        Assert.True(await logoutClient.LogoutAsync("sid.secret"));
        Assert.Equal("/api/signgate/token/logout", logoutHandler.LastRequest!.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task 业务失败与传输失败_返回Failed不抛()
    {
        var businessFailure = CreateClient(new RecordingHandler("""{"code":-200,"message":"账号异常","data":null}"""));
        var failed = await businessFailure.MintAsync(new MintTokenRequest { Provider = "apex", UserId = 1, AppId = 1, SubjectId = 1 });
        Assert.False(failed.IsSuccess);
        Assert.Equal("账号异常", failed.Error);

        var broken = CreateClient(new RecordingHandler(HttpStatusCode.InternalServerError, "boom"));
        var transport = await broken.RefreshAsync("sid.secret");
        Assert.False(transport.IsSuccess);
        Assert.Equal("登录中心暂时不可用", transport.Error);

        Assert.False(await broken.LogoutAsync("sid.secret"));
        Assert.False((await businessFailure.RefreshAsync(null)).IsSuccess);
    }

    [Fact]
    public async Task 未配置InternalToken_内部签发失败闭合()
    {
        var handler = new RecordingHandler("""{"code":200,"message":"successful","data":{}}""");
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://signgate.test") };
        var client = new SignGateClient(
            http,
            Microsoft.Extensions.Options.Options.Create(new SignGateClientOptions { BaseUrl = "http://signgate.test" }),
            new VivInternalTokenOptions { ServiceName = ServiceName, InternalToken = "" },
            new RecordingLogger());

        var result = await client.MintAsync(new MintTokenRequest { Provider = "apex", UserId = 1, AppId = 1, SubjectId = 1 });

        Assert.False(result.IsSuccess);
        Assert.Null(handler.LastRequest);
    }

    private static SignGateClient CreateClient(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://signgate.test") };
        return new SignGateClient(
            http,
            Microsoft.Extensions.Options.Options.Create(new SignGateClientOptions { BaseUrl = "http://signgate.test" }),
            new VivInternalTokenOptions { ServiceName = ServiceName, InternalToken = Secret },
            new RecordingLogger());
    }


    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public RecordingHandler(string body) : this(HttpStatusCode.OK, body)
        {
        }

        public RecordingHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            };
        }
    }
}
