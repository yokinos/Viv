using System.Net;
using System.Text;
using Viv.Fakes;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Pulsar;

namespace Viv.Nana.Tests
{
    /// <summary>
    /// Pulsar 启动期命名空间校验：用假 HTTP handler 模拟 Pulsar Admin REST，
    /// 钉住「存在放行 / 缺失失败且列出全部缺失 / 鉴权/网络/非 2xx 的报错可定位 / 未配 AdminUrl 跳过并告警」。
    /// </summary>
    public class PulsarNamespaceValidationTests
    {
        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

            public List<(string Url, string? Auth)> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add((
                    request.RequestUri!.ToString(),
                    request.Headers.TryGetValues("Authorization", out var values) ? values.FirstOrDefault() : null));
                return Task.FromResult(_responder(request));
            }
        }

        private static NanaOptions Options(string? adminUrl = "http://admin:8080", string? token = null, params PulsarRouteOptions[] routes)
        {
            var options = new NanaOptions { Provider = MqProvider.Pulsar };
            options.Pulsar.AdminUrl = adminUrl;
            options.Pulsar.AuthToken = token;
            options.Pulsar.Routes.AddRange(routes);
            return options;
        }

        private static HttpResponseMessage Respond(HttpStatusCode status, string body = "")
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "text/plain") };

        private static PulsarNamespaceStartupValidator Validator(
            NanaOptions options, StubHandler handler, RecordingLogger? logger = null)
            => new(options, new DefaultPulsarTenantRouter(options), logger, new HttpClient(handler));

        private static Task Start(PulsarNamespaceStartupValidator validator)
            => validator.StartAsync(CancellationToken.None);

        [Fact]
        public async Task 全部命名空间存在_校验通过并逐个请求()
        {
            var options = Options(routes: new PulsarRouteOptions { SubjectId = 7, Tenant = "public", Namespace = "vip" });
            var handler = new StubHandler(_ => Respond(HttpStatusCode.OK));
            var logger = new RecordingLogger();

            await Start(Validator(options, handler, logger));

            Assert.Equal(
                [
                    "http://admin:8080/admin/v2/namespaces/public/default",
                    "http://admin:8080/admin/v2/namespaces/public/vip"
                ],
                handler.Requests.Select(r => r.Url));
            Assert.Single(logger.Infos);
            Assert.Contains("通过", logger.Infos[0]);
            Assert.Empty(logger.Warnings);
        }

        [Fact]
        public async Task 带AuthToken_请求带Bearer头()
        {
            var handler = new StubHandler(_ => Respond(HttpStatusCode.OK));

            await Start(Validator(Options(token: "tok-123"), handler));

            Assert.All(handler.Requests, r => Assert.Equal("Bearer tok-123", r.Auth));
        }

        [Fact]
        public async Task 有命名空间不存在_抛错并列出全部缺失及创建命令()
        {
            var options = Options(routes:
            [
                new PulsarRouteOptions { SubjectId = 7, Tenant = "public", Namespace = "vip" },
                new PulsarRouteOptions { SubjectId = 8, Tenant = "vip", Namespace = "ns-2" }
            ]);
            var handler = new StubHandler(_ => Respond(HttpStatusCode.NotFound));
            var validator = Validator(options, handler);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(validator));

            Assert.Contains("public/default", ex.Message);
            Assert.Contains("public/vip", ex.Message);
            Assert.Contains("vip/ns-2", ex.Message);
            Assert.Contains("pulsar-admin namespaces create public/vip", ex.Message);
            Assert.Equal(3, handler.Requests.Count); // 先检查完全部目标再一次性报
        }

        [Fact]
        public async Task 部分缺失_只列出缺失的目标()
        {
            var options = Options(routes: new PulsarRouteOptions { SubjectId = 7, Tenant = "public", Namespace = "vip" });
            var handler = new StubHandler(req => req.RequestUri!.ToString().EndsWith("/public/default")
                ? Respond(HttpStatusCode.OK)
                : Respond(HttpStatusCode.NotFound));
            var validator = Validator(options, handler);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(validator));

            Assert.Contains("public/vip", ex.Message);
            Assert.DoesNotContain("public/default", ex.Message);
        }

        [Fact]
        public async Task AdminUrl未配置_跳过校验并记Warning()
        {
            var handler = new StubHandler(_ => throw new InvalidOperationException("不该发请求"));
            var logger = new RecordingLogger();

            await Start(Validator(Options(adminUrl: null), handler, logger));

            Assert.Empty(handler.Requests);
            Assert.Single(logger.Warnings);
            Assert.Contains("跳过", logger.Warnings[0]);
            Assert.Contains("AdminUrl", logger.Warnings[0]);
        }

        [Fact]
        public async Task Admin拒绝访问_抛错提示AuthToken()
        {
            var handler = new StubHandler(_ => Respond(HttpStatusCode.Unauthorized));
            var validator = Validator(Options(), handler);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(validator));

            Assert.Contains("401", ex.Message);
            Assert.Contains("AuthToken", ex.Message);
        }

        [Fact]
        public async Task Admin返回非2xx_抛错带状态与响应体()
        {
            var handler = new StubHandler(_ => Respond(HttpStatusCode.InternalServerError, "pulsar-admin exploded"));
            var validator = Validator(Options(), handler);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(validator));

            Assert.Contains("500", ex.Message);
            Assert.Contains("pulsar-admin exploded", ex.Message);
        }

        [Fact]
        public async Task Admin不可达_抛错提示AdminUrl并保留底层异常()
        {
            var handler = new StubHandler(_ => throw new HttpRequestException("connection refused"));
            var validator = Validator(Options(adminUrl: "http://admin:9999"), handler);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(validator));

            Assert.Contains("http://admin:9999", ex.Message);
            Assert.Contains("connection refused", ex.Message);
            Assert.IsType<HttpRequestException>(ex.InnerException);
        }

        [Theory]
        [InlineData("ftp://admin:8080")]
        [InlineData("localhost:8080")]
        [InlineData("not a url")]
        public void 非法AdminUrl_配置校验即抛(string adminUrl)
        {
            var options = Options(adminUrl: adminUrl);

            var ex = Assert.Throws<InvalidOperationException>(() => PulsarTopology.ValidateOptions(options.Pulsar));
            Assert.Contains("AdminUrl", ex.Message);
        }

        [Fact]
        public void AdminUrl为空_配置校验放行()
        {
            PulsarTopology.ValidateOptions(Options(adminUrl: null).Pulsar);
        }
    }
}
