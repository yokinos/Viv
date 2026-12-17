using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Options;

using Viv.Contracts.Interface;
using Viv.Contracts.Models;
using Viv.Contracts.Options;
using Viv.Log;
using Viv.SignGate.Proxy.Contracts;
using Viv.SignGate.Core.Options;
using Viv.SignGate.Core.Sessions;

namespace Viv.SignGate.Core.Service
{
    /// <summary>
    /// 登录中心令牌服务：内部签发 / 刷新轮换 / 注销。
    ///
    /// 只信任已经由 provider 校验过的身份事实；签发前校验调用方白名单与必填声明。
    /// 刷新令牌是 <c>{sessionId}.{secret}</c>，存储只留 secret 的 SHA-256 哈希；
    /// 轮换由会话存储原子完成，旧刷新令牌用一次即失效。
    /// </summary>
    public sealed class SignGateTokenService : ISignGateTokenService
    {
        private const string UserTypeClaim = "UserType";
        private const int MaxRoles = 64;
        private const string InvalidRefreshMessage = "登录凭证已失效，请重新登录";

        private readonly SignGateOptions _options;
        private readonly ITokenService _tokenService;
        private readonly ISignGateSessionStore _sessions;
        private readonly ILoggerContract _logger;
        private readonly TimeProvider _time;

        public SignGateTokenService(
            IOptions<SignGateOptions> options,
            ITokenService tokenService,
            ISignGateSessionStore sessions,
            ILoggerContract logger,
            TimeProvider? timeProvider = null)
        {
            _options = options.Value;
            _tokenService = tokenService;
            _sessions = sessions;
            _logger = logger;
            _time = timeProvider ?? TimeProvider.System;
        }

        public async Task<SignGateResult<SignGateTokenOutput>> MintAsync(
            MintTokenRequest request,
            string callerService,
            CancellationToken cancellationToken = default)
        {
            if (request is null)
                return SignGateResult<SignGateTokenOutput>.Failed("请求不能为空");

            var provider = request.Provider?.Trim() ?? string.Empty;
            var caller = callerService?.Trim() ?? string.Empty;

            if (provider.Length == 0)
                return SignGateResult<SignGateTokenOutput>.Failed("provider 不能为空");
            if (!IsCallerAllowed(provider, caller))
            {
                _logger.Warning($"SignGate 拒绝签发：调用方 {caller} 无权以 provider={provider} 签发令牌");
                return SignGateResult<SignGateTokenOutput>.Failed("无权为该 provider 签发令牌");
            }

            if (request.UserId <= 0 || request.AppId <= 0 || request.SubjectId <= 0)
                return SignGateResult<SignGateTokenOutput>.Failed("用户、应用与主体标识必须大于 0");
            if (request.UserType < 0 || request.UserType > byte.MaxValue)
                return SignGateResult<SignGateTokenOutput>.Failed("用户类型无效");

            var roles = NormalizeRoles(request.Roles, out var rolesError);
            if (rolesError is not null)
                return SignGateResult<SignGateTokenOutput>.Failed(rolesError);

            var now = _time.GetUtcNow();
            var days = Math.Max(1, _options.RefreshTokenDays);
            var sessionId = Guid.NewGuid().ToString("N");
            var secret = CreateSecret();
            var refreshToken = JoinRefreshToken(sessionId, secret);

            var session = new SignGateSession
            {
                SessionId = sessionId,
                Provider = provider,
                UserType = request.UserType,
                UserId = request.UserId,
                AppId = request.AppId,
                SubjectId = request.SubjectId,
                UserName = request.UserName?.Trim() ?? string.Empty,
                Roles = roles,
                RefreshTokenHash = HashSecret(secret),
                RefreshTokenExpiresAt = now.AddDays(days),
                CreatedAt = now,
                UpdatedAt = now,
            };

            var accessToken = GenerateAccessToken(session);
            await _sessions.SaveAsync(session, cancellationToken).ConfigureAwait(false);

            return SignGateResult<SignGateTokenOutput>.Success(ToOutput(
                session, accessToken, now.AddMinutes(Math.Max(1, _tokenService.GetOptions().ExpireMinutes)), refreshToken));
        }

        public async Task<SignGateResult<SignGateTokenOutput>> RefreshAsync(
            string? refreshToken,
            CancellationToken cancellationToken = default)
        {
            if (!TryParseRefreshToken(refreshToken, out var sessionId, out var secret))
                return SignGateResult<SignGateTokenOutput>.Failed(InvalidRefreshMessage);

            var session = await _sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
            var now = _time.GetUtcNow();
            if (session is null || session.RefreshTokenExpiresAt <= now)
                return SignGateResult<SignGateTokenOutput>.Failed(InvalidRefreshMessage);

            var presentedHash = HashSecret(secret);
            if (!FixedTimeEquals(session.RefreshTokenHash, presentedHash))
            {
                _logger.Warning($"SignGate 刷新令牌不匹配：session={sessionId}");
                return SignGateResult<SignGateTokenOutput>.Failed(InvalidRefreshMessage);
            }

            var newSecret = CreateSecret();
            var newHash = HashSecret(newSecret);
            var newExpiresAt = now.AddDays(Math.Max(1, _options.RefreshTokenDays));

            var rotated = await _sessions
                .TryRotateRefreshAsync(sessionId, presentedHash, newHash, newExpiresAt, cancellationToken)
                .ConfigureAwait(false);
            if (!rotated)
                return SignGateResult<SignGateTokenOutput>.Failed(InvalidRefreshMessage);

            session.RefreshTokenHash = newHash;
            session.RefreshTokenExpiresAt = newExpiresAt;
            session.UpdatedAt = now;

            return SignGateResult<SignGateTokenOutput>.Success(ToOutput(
                session,
                GenerateAccessToken(session),
                now.AddMinutes(Math.Max(1, _tokenService.GetOptions().ExpireMinutes)),
                JoinRefreshToken(sessionId, newSecret)));
        }

        public async Task<bool> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
        {
            if (!TryParseRefreshToken(refreshToken, out var sessionId, out var secret))
                return false;

            var session = await _sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
            if (session is null || session.RefreshTokenExpiresAt <= _time.GetUtcNow()) return false;

            if (!FixedTimeEquals(session.RefreshTokenHash, HashSecret(secret)))
                return false;

            return await _sessions.RevokeAsync(sessionId, cancellationToken).ConfigureAwait(false);
        }

        private bool IsCallerAllowed(string provider, string callerService)
        {
            if (callerService.Length == 0) return false;

            var providerOptions = _options.Providers
                .FirstOrDefault(x => string.Equals(x.Name?.Trim(), provider, StringComparison.OrdinalIgnoreCase));
            if (providerOptions is null) return false;

            return providerOptions.CallerServices
                .Any(x => string.Equals(x?.Trim(), callerService, StringComparison.OrdinalIgnoreCase));
        }

        private static SignGateTokenOutput ToOutput(
            SignGateSession session,
            string accessToken,
            DateTimeOffset accessExpiresAt,
            string refreshToken)
            => new()
            {
                AccessToken = accessToken,
                AccessTokenExpiresAt = accessExpiresAt,
                RefreshToken = refreshToken,
                RefreshTokenExpiresAt = session.RefreshTokenExpiresAt,
                SessionId = session.SessionId,
                Provider = session.Provider,
                UserType = session.UserType,
                UserId = session.UserId,
                AppId = session.AppId,
                SubjectId = session.SubjectId,
                UserName = session.UserName,
            };

        private string GenerateAccessToken(SignGateSession session)
        {
            var payload = new TokenPayload
            {
                AppId = session.AppId,
                SubjectId = session.SubjectId,
                UserId = session.UserId,
                UserName = session.UserName,
                Roles = session.Roles.ToList(),
                Provider = session.Provider,
                SessionId = session.SessionId,
                Extensions = new Dictionary<string, string>
                {
                    [UserTypeClaim] = session.UserType.ToString(CultureInfo.InvariantCulture),
                },
            };

            return _tokenService.GenerateToken(payload);
        }

        private static List<string> NormalizeRoles(List<string>? roles, out string? error)
        {
            error = null;
            if (roles is null || roles.Count == 0) return [];

            var normalized = roles
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (normalized.Count > MaxRoles)
            {
                error = $"角色数量超过上限（{MaxRoles}）";
                return [];
            }

            return normalized;
        }

        private static string CreateSecret()
        {
            var bytes = RandomNumberGenerator.GetBytes(32);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static string JoinRefreshToken(string sessionId, string secret) => $"{sessionId}.{secret}";

        private static bool TryParseRefreshToken(string? token, out string sessionId, out string secret)
        {
            sessionId = string.Empty;
            secret = string.Empty;
            if (string.IsNullOrWhiteSpace(token)) return false;

            var separator = token.IndexOf('.');
            if (separator <= 0 || separator >= token.Length - 1) return false;

            sessionId = token[..separator];
            secret = token[(separator + 1)..];
            return sessionId.Length > 0 && secret.Length > 0;
        }

        private static string HashSecret(string secret)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

        private static bool FixedTimeEquals(string? left, string? right)
        {
            if (left is null || right is null) return false;
            var a = Encoding.UTF8.GetBytes(left);
            var b = Encoding.UTF8.GetBytes(right);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
    }
}
