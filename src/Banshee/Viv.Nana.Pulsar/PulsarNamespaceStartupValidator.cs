using System.Net;
using Microsoft.Extensions.Hosting;
using Viv.Log;
using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 启动期命名空间校验。
    ///
    /// 为什么需要：Pulsar 只会自动建 topic，不会自动建 tenant/namespace —— 路由目标不存在时，
    /// 运行期表现为监听器循环刷 <c>TopicNotFoundException: Namespace not found</c>、消息一直发不出去，
    /// 排查要绕到 broker 管理侧。这里在宿主启动阶段（注册顺序排在 Wolverine 之前，早于任何监听器）
    /// 用 Pulsar Admin REST 检查 <see cref="IPulsarTenantRouter.AllTargets"/> 里每个 tenant/namespace，
    /// 缺失直接抛错中止启动，并在异常里给出 <c>pulsar-admin namespaces create</c> 命令。
    ///
    /// 配置：<see cref="PulsarOptions.AdminUrl"/>（如 <c>http://localhost:8080</c>）；
    /// 为空则跳过校验并记一条 Warning（沿用「不配不启用」惯例）。认证复用 <see cref="PulsarOptions.AuthToken"/>，
    /// 以 <c>Authorization: Bearer</c> 发送。只读 GET，不创建任何 topic。
    /// </summary>
    internal sealed class PulsarNamespaceStartupValidator : IHostedService, IDisposable
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

        private readonly NanaOptions _options;
        private readonly IPulsarTenantRouter _router;
        private readonly ILoggerContract? _logger;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;

        /// <param name="httpClient">null = 自建（超时 5s）；测试可注入带假 handler 的客户端</param>
        public PulsarNamespaceStartupValidator(
            NanaOptions options,
            IPulsarTenantRouter router,
            ILoggerContract? logger = null,
            HttpClient? httpClient = null)
        {
            _options = options;
            _router = router;
            _logger = logger;
            _ownsHttpClient = httpClient is null;
            _httpClient = httpClient ?? new HttpClient { Timeout = RequestTimeout };
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            var pulsar = _options.Pulsar;
            if (string.IsNullOrWhiteSpace(pulsar?.AdminUrl))
            {
                _logger?.Warning(
                    "Pulsar.AdminUrl 未配置，跳过启动期命名空间存在性校验（Pulsar 不会自动创建 namespace，" +
                    "路由目标需由管理侧预先创建，否则运行期会报 Namespace not found）");
                return;
            }

            var adminUrl = pulsar.AdminUrl.TrimEnd('/');
            var targets = _router.AllTargets;
            var missing = new List<PulsarNamespaceRef>();

            foreach (var target in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await CheckTargetAsync(adminUrl, pulsar.AuthToken, target, missing, cancellationToken).ConfigureAwait(false);
            }

            if (missing.Count > 0)
            {
                var details = string.Join("；", missing.Select(t =>
                    $"{t.Tenant}/{t.Namespace}（执行 pulsar-admin namespaces create {t.Tenant}/{t.Namespace}）"));
                throw new InvalidOperationException(
                    $"Pulsar 启动期校验失败：以下命名空间不存在：{details}。" +
                    "请先在集群上创建命名空间，或检查 Pulsar.Routes / Pulsar.Tenant / Pulsar.Namespace / 自定义 IPulsarTenantRouter。");
            }

            _logger?.Info(
                "Pulsar 启动期命名空间校验通过：{0} 个目标（{1}）",
                targets.Count,
                string.Join(", ", targets.Select(t => $"{t.Tenant}/{t.Namespace}")));
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose()
        {
            if (_ownsHttpClient)
                _httpClient.Dispose();
        }

        private async Task CheckTargetAsync(
            string adminUrl,
            string? authToken,
            PulsarNamespaceRef target,
            List<PulsarNamespaceRef> missing,
            CancellationToken cancellationToken)
        {
            var url = $"{adminUrl}/admin/v2/namespaces/{Uri.EscapeDataString(target.Tenant)}/{Uri.EscapeDataString(target.Namespace)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(authToken))
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {authToken}");

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Pulsar 启动期校验失败：无法访问 Pulsar Admin（{adminUrl}）检查命名空间 {target.Tenant}/{target.Namespace}：{ex.Message}。" +
                    "请检查 Pulsar.AdminUrl 是否正确（默认 HTTP 管理端口通常为 8080）以及管理端是否可达；" +
                    "不需要该校验可清空 AdminUrl。", ex);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    missing.Add(target);
                    return;
                }

                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    throw new InvalidOperationException(
                        $"Pulsar 启动期校验失败：Pulsar Admin（{adminUrl}）拒绝访问（{(int)response.StatusCode} {response.StatusCode}）。" +
                        "请检查 Pulsar.AuthToken 是否具备查询命名空间的权限（或清空 AdminUrl 跳过校验）。");
                }

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    throw new InvalidOperationException(
                        $"Pulsar 启动期校验失败：查询命名空间 {target.Tenant}/{target.Namespace} 返回 {(int)response.StatusCode} {response.StatusCode}。响应：{Trim(body)}");
                }
            }
        }

        private static string Trim(string? text)
            => string.IsNullOrEmpty(text) ? "<empty>" : (text.Length <= 300 ? text : text[..300] + "...");
    }
}
