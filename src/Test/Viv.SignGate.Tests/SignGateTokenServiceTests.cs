using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;

using Microsoft.Extensions.Options;
using Viv.Contracts.Abstractions.Options;
using Viv.Fakes;
using Viv.Sandrone.Impl;
using Viv.SignGate.Proxy.Contracts;
using Viv.SignGate.Core.Options;
using Viv.SignGate.Core.Security;
using Viv.SignGate.Proxy.Security;
using Viv.SignGate.Core.Service;
using Viv.SignGate.Core.Sessions;
using Viv.Contracts;

namespace Viv.SignGate.Tests;

public class SignGateTokenServiceTests
{
    private const string Issuer = "viv-test-issuer";
    private const string Audience = "viv-test-audience";
    private const string Provider = "apex";
    private const string Caller = "viv.apex.api";

    private static readonly Lazy<(string PrivatePem, string PublicPem)> Keys = new(() =>
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    });

    [Fact]
    public async Task 内部签发_写入统一声明并只存刷新令牌哈希()
    {
        var h = new Harness();
        var request = NewRequest(roles: ["admin", "auditor"]);

        var result = await h.Service.MintAsync(request, Caller);

        Assert.True(result.IsSuccess, result.Error);
        var output = result.Data!;
        Assert.NotEmpty(output.AccessToken);
        Assert.NotEmpty(output.RefreshToken);
        Assert.NotEmpty(output.SessionId);
        Assert.Equal(h.Time.GetUtcNow().AddMinutes(30), output.AccessTokenExpiresAt);
        Assert.Equal(h.Time.GetUtcNow().AddDays(30), output.RefreshTokenExpiresAt);

        var payload = h.Verifier.ParseToken(output.AccessToken)!;
        Assert.Equal(request.UserId, payload.UserId);
        Assert.Equal(request.AppId, payload.AppId);
        Assert.Equal(request.SubjectId, payload.SubjectId);
        Assert.Equal("测试用户", payload.UserName);
        Assert.Equal(Provider, payload.Provider);
        Assert.Equal(output.SessionId, payload.SessionId);
        Assert.Equal(["admin", "auditor"], payload.Roles);
        Assert.Equal("3", payload.Extensions["UserType"]);

        // 会话里不存明文刷新令牌
        var session = Assert.IsType<SignGateSession>(h.Store.Sessions[output.SessionId]);
        Assert.Equal(64, session.RefreshTokenHash.Length);
        Assert.DoesNotContain(output.RefreshToken.Split('.')[1], session.RefreshTokenHash);
        Assert.StartsWith(output.SessionId + ".", output.RefreshToken);
        Assert.Equal(request.UserType, session.UserType);
        Assert.Equal(request.UserId, session.UserId);
    }

    [Fact]
    public async Task 签发_调用方不在provider白名单被拒绝()
    {
        var h = new Harness();

        var wrongCaller = await h.Service.MintAsync(NewRequest(), "viv.other.api");
        var unknownProvider = await h.Service.MintAsync(new MintTokenRequest
        {
            Provider = "unknown",
            UserType = 0,
            UserId = 1,
            AppId = 1,
            SubjectId = 1,
            UserName = "x",
        }, Caller);

        Assert.False(wrongCaller.IsSuccess);
        Assert.False(unknownProvider.IsSuccess);
        Assert.Empty(h.Store.Sessions);

        // provider / caller 白名单大小写不敏感
        var caseInsensitive = await h.Service.MintAsync(NewRequest(provider: "APEX"), "VIV.APEX.API");
        Assert.True(caseInsensitive.IsSuccess, caseInsensitive.Error);
    }

    [Fact]
    public async Task 签发_非法身份字段被拒绝()
    {
        var h = new Harness();

        Assert.False((await h.Service.MintAsync(NewRequest(userId: 0), Caller)).IsSuccess);
        Assert.False((await h.Service.MintAsync(NewRequest(appId: 0), Caller)).IsSuccess);
        Assert.False((await h.Service.MintAsync(NewRequest(subjectId: 0), Caller)).IsSuccess);
        Assert.False((await h.Service.MintAsync(NewRequest(userType: 300), Caller)).IsSuccess);
        Assert.False((await h.Service.MintAsync(NewRequest(roles: Enumerable.Range(0, 65).Select(i => $"r{i}").ToList()), Caller)).IsSuccess);
        Assert.Empty(h.Store.Sessions);
    }

    [Fact]
    public async Task 刷新轮换_旧刷新令牌立即失效且身份声明保持()
    {
        var h = new Harness();
        var minted = (await h.Service.MintAsync(NewRequest(roles: ["admin"]), Caller)).Data!;

        h.Time.Advance(TimeSpan.FromMinutes(5));
        var refreshed = await h.Service.RefreshAsync(minted.RefreshToken);

        Assert.True(refreshed.IsSuccess, refreshed.Error);
        var next = refreshed.Data!;
        Assert.Equal(minted.SessionId, next.SessionId);
        Assert.NotEqual(minted.RefreshToken, next.RefreshToken);

        // 两次签发可能落在同一秒，访问令牌字符串可以相同（同声明同 exp），但身份声明必须一致
        var payload = h.Verifier.ParseToken(next.AccessToken)!;
        Assert.Equal(3, payload.UserId);
        Assert.Equal(Provider, payload.Provider);
        Assert.Equal(minted.SessionId, payload.SessionId);
        Assert.Equal(["admin"], payload.Roles);

        // 旧刷新令牌重放失败；篡改 secret 也失败
        Assert.False((await h.Service.RefreshAsync(minted.RefreshToken)).IsSuccess);
        var tampered = next.SessionId + "." + new string('A', 40);
        Assert.False((await h.Service.RefreshAsync(tampered)).IsSuccess);

        // 新刷新令牌仍可用
        var again = await h.Service.RefreshAsync(next.RefreshToken);
        Assert.True(again.IsSuccess, again.Error);
    }

    [Fact]
    public async Task 注销_吊销会话后刷新失败()
    {
        var h = new Harness();
        var minted = (await h.Service.MintAsync(NewRequest(), Caller)).Data!;

        Assert.True(await h.Service.LogoutAsync(minted.RefreshToken));
        Assert.False(await h.Service.LogoutAsync(minted.RefreshToken));
        Assert.False((await h.Service.RefreshAsync(minted.RefreshToken)).IsSuccess);
        Assert.Empty(h.Store.Sessions);
    }

    [Fact]
    public async Task 刷新与注销_过期会话与非法令牌被拒绝()
    {
        var h = new Harness();
        var minted = (await h.Service.MintAsync(NewRequest(), Caller)).Data!;

        h.Time.Advance(TimeSpan.FromDays(31));

        Assert.False((await h.Service.RefreshAsync(minted.RefreshToken)).IsSuccess);
        Assert.False(await h.Service.LogoutAsync(minted.RefreshToken));
        Assert.False((await h.Service.RefreshAsync("no-dot")).IsSuccess);
        Assert.False((await h.Service.RefreshAsync(null)).IsSuccess);
    }

    [Fact]
    public void 内部认证头_签名校验通过且篡改被拒()
    {
        const string secret = "internal-secret-0123456789";
        var headers = SignGateInternalAuth.CreateHeaders(Caller, secret);
        string Read(string name) => headers.TryGetValue(name, out var v) ? v : string.Empty;

        Assert.True(SignGateInternalAuth.TryAuthenticate(Read, secret, out var serviceName));
        Assert.Equal(Caller, serviceName);

        Assert.False(SignGateInternalAuth.TryAuthenticate(Read, "other-secret", out _));
        Assert.False(SignGateInternalAuth.TryAuthenticate(name => name == VivHeaderContract.ServiceName ? "viv.other.api" : Read(name), secret, out _));
        Assert.False(SignGateInternalAuth.TryAuthenticate(Read, null, out _));
    }

    [Fact]
    public void Jwks导出公钥参数与Kid()
    {
        var (_, publicPem) = Keys.Value;
        var doc = SignGateJwks.Build(new TokenOptions
        {
            PublicKey = publicPem,
            KeyId = "signgate-1",
            Issuer = Issuer,
            Audience = Audience,
        });

        Assert.NotNull(doc);
        var key = Assert.Single(doc!.Keys);
        Assert.Equal("RSA", key.Kty);
        Assert.Equal("sig", key.Use);
        Assert.Equal("RS256", key.Alg);
        Assert.Equal("signgate-1", key.Kid);
        Assert.NotEmpty(key.N);
        Assert.Equal("AQAB", key.E);
        Assert.DoesNotContain('+', key.N);
        Assert.DoesNotContain('/', key.N);
        Assert.DoesNotContain('=', key.N);
        Assert.Null(SignGateJwks.Build(new TokenOptions()));
    }

    private static MintTokenRequest NewRequest(
        string provider = Provider,
        int userType = 3,
        long userId = 3,
        long appId = 11,
        long subjectId = 22,
        List<string>? roles = null)
        => new()
        {
            Provider = provider,
            UserType = userType,
            UserId = userId,
            AppId = appId,
            SubjectId = subjectId,
            UserName = "测试用户",
            Roles = roles ?? [],
        };

    private sealed class Harness
    {
        public TestTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));

        public FakeSessionStore Store { get; } = new();

        public JwtTokenService Verifier { get; }

        public SignGateTokenService Service { get; }

        public Harness()
        {
            var (privatePem, publicPem) = Keys.Value;

            var verifierOptions = new TokenOptions
            {
                PublicKey = publicPem,
                Issuer = Issuer,
                Audience = Audience,
                ExpireMinutes = 30,
            };
            Verifier = new JwtTokenService(Microsoft.Extensions.Options.Options.Create(verifierOptions));

            var signerOptions = new TokenOptions
            {
                PrivateKey = privatePem,
                KeyId = "signgate-1",
                Issuer = Issuer,
                Audience = Audience,
                ExpireMinutes = 30,
            };
            var signer = new JwtTokenService(Microsoft.Extensions.Options.Options.Create(signerOptions));

            var options = new SignGateOptions
            {
                RefreshTokenDays = 30,
                Providers =
                [
                    new SignGateProviderOptions { Name = Provider, CallerServices = [Caller] }
                ]
            };

            Service = new SignGateTokenService(
                Microsoft.Extensions.Options.Options.Create(options),
                signer,
                Store,
                new RecordingLogger(),
                Time);
        }
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public TestTimeProvider(DateTimeOffset start) => _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

    private sealed class FakeSessionStore : ISignGateSessionStore
    {
        public Dictionary<string, SignGateSession> Sessions { get; } = new(StringComparer.Ordinal);

        public Task SaveAsync(SignGateSession session, CancellationToken cancellationToken = default)
        {
            Sessions[session.SessionId] = Clone(session);
            return Task.CompletedTask;
        }

        public Task<SignGateSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Sessions.TryGetValue(sessionId, out var session) ? Clone(session) : null);
        }

        public Task<bool> TryRotateRefreshAsync(
            string sessionId,
            string expectedHash,
            string newHash,
            DateTimeOffset newExpiresAt,
            CancellationToken cancellationToken = default)
        {
            if (!Sessions.TryGetValue(sessionId, out var session)) return Task.FromResult(false);
            if (!string.Equals(session.RefreshTokenHash, expectedHash, StringComparison.Ordinal)) return Task.FromResult(false);
            session.RefreshTokenHash = newHash;
            session.RefreshTokenExpiresAt = newExpiresAt;
            return Task.FromResult(true);
        }

        public Task<bool> RevokeAsync(string sessionId, CancellationToken cancellationToken = default)
            => Task.FromResult(Sessions.Remove(sessionId));

        private static SignGateSession Clone(SignGateSession s) => new()
        {
            SessionId = s.SessionId,
            Provider = s.Provider,
            UserType = s.UserType,
            UserId = s.UserId,
            AppId = s.AppId,
            SubjectId = s.SubjectId,
            UserName = s.UserName,
            Roles = s.Roles.ToList(),
            RefreshTokenHash = s.RefreshTokenHash,
            RefreshTokenExpiresAt = s.RefreshTokenExpiresAt,
            CreatedAt = s.CreatedAt,
            UpdatedAt = s.UpdatedAt,
        };
    }
}
