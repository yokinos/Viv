using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.Options;
using Viv.Contracts.Abstractions.Options;
using Viv.Log;
using Viv.SignGate.Proxy.Contracts;
using Viv.SignGate.Proxy.Options;
using Viv.SignGate.Proxy.Security;

namespace Viv.SignGate.Proxy.Clients
{
    /// <summary>
    /// 业务服务 → 登录中心的 HTTP 客户端：内部签发、刷新、注销。
    /// 请求带 <c>x-viv-servicename</c> + <c>x-request-token</c> 内部签名；
    /// 中心不可达/返回业务失败时返回 <see cref="SignGateResult{T}"/>.Failed，不静默降级本地签发。
    /// </summary>
    public interface ISignGateClient
    {
        Task<SignGateResult<SignGateTokenOutput>> MintAsync(MintTokenRequest request, CancellationToken cancellationToken = default);

        Task<SignGateResult<SignGateTokenOutput>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default);

        Task<bool> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);
    }

    public sealed class SignGateClient : ISignGateClient
    {
        private const string MintPath = "api/signgate/token/internal/mint";
        private const string RefreshPath = "api/signgate/token/refresh";
        private const string LogoutPath = "api/signgate/token/logout";
        private const int SuccessCode = 200;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly VivInternalTokenOptions _internalTokens;
        private readonly ILoggerContract _logger;

        public SignGateClient(
            HttpClient http,
            IOptions<SignGateClientOptions> options,
            VivInternalTokenOptions internalTokens,
            ILoggerContract logger)
        {
            _http = http;
            _internalTokens = internalTokens;
            _logger = logger;

            var baseUrl = options.Value.BaseUrl;
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("SignGateClientOption.BaseUrl 未配置");
            }

            if (_http.BaseAddress is null)
            {
                _http.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
            }
        }

        public async Task<SignGateResult<SignGateTokenOutput>> MintAsync(MintTokenRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null)
                return SignGateResult<SignGateTokenOutput>.Failed("签发请求不能为空");

            return await PostForTokenAsync(MintPath, request, withInternalAuth: true, cancellationToken).ConfigureAwait(false);
        }

        public Task<SignGateResult<SignGateTokenOutput>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
                return Task.FromResult(SignGateResult<SignGateTokenOutput>.Failed("登录凭证已失效，请重新登录"));

            return PostForTokenAsync(RefreshPath, new RefreshTokenRequest { RefreshToken = refreshToken }, withInternalAuth: false, cancellationToken);
        }

        public async Task<bool> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(refreshToken)) return false;

            var envelope = await PostAsync<LogoutRequest, object>(
                LogoutPath,
                new LogoutRequest { RefreshToken = refreshToken },
                withInternalAuth: false,
                cancellationToken).ConfigureAwait(false);
            return envelope is { Code: SuccessCode };
        }

        private async Task<SignGateResult<SignGateTokenOutput>> PostForTokenAsync<TRequest>(
            string path,
            TRequest request,
            bool withInternalAuth,
            CancellationToken cancellationToken)
        {
            var envelope = await PostAsync<TRequest, SignGateTokenOutput>(path, request, withInternalAuth, cancellationToken).ConfigureAwait(false);
            if (envelope is null)
                return SignGateResult<SignGateTokenOutput>.Failed("登录中心暂时不可用");

            if (envelope.Code == SuccessCode && envelope.Data is not null)
                return SignGateResult<SignGateTokenOutput>.Success(envelope.Data);

            return SignGateResult<SignGateTokenOutput>.Failed(envelope.Message ?? "登录中心签发失败");
        }

        private async Task<ApiEnvelope<TResponse>?> PostAsync<TRequest, TResponse>(
            string path,
            TRequest body,
            bool withInternalAuth,
            CancellationToken cancellationToken)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(body, options: JsonOptions),
            };

            if (withInternalAuth)
            {
                if (string.IsNullOrWhiteSpace(_internalTokens.InternalToken)
                    || string.IsNullOrWhiteSpace(_internalTokens.ServiceName))
                {
                    _logger.Error("调用 SignGate 内部签发失败：未配置 EnvOption.InternalToken 或 EnvOption.ServiceName");
                    return null;
                }

                foreach (var header in SignGateInternalAuth.CreateHeaders(_internalTokens.ServiceName, _internalTokens.InternalToken))
                {
                    message.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            try
            {
                using var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.Error($"调用 SignGate 失败：{path}，HTTP {(int)response.StatusCode}");
                    return null;
                }

                var envelope = await response.Content
                    .ReadFromJsonAsync<ApiEnvelope<TResponse>>(JsonOptions, cancellationToken)
                    .ConfigureAwait(false);

                if (envelope is null)
                {
                    _logger.Error($"调用 SignGate 返回空响应：{path}，HTTP {(int)response.StatusCode}");
                }

                return envelope;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.Error($"调用 SignGate 超时：{path}");
                return null;
            }
            catch (HttpRequestException ex)
            {
                _logger.Error($"调用 SignGate 失败：{path}", ex);
                return null;
            }
            catch (JsonException ex)
            {
                _logger.Error($"解析 SignGate 响应失败：{path}", ex);
                return null;
            }
        }

        private sealed class ApiEnvelope<T>
        {
            public int Code { get; set; }

            public string? Message { get; set; }

            public T? Data { get; set; }
        }
    }
}
