using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Viv.Contracts;
using Viv.Contracts.Exceptions;
using Viv.Contracts.Abstractions.Models;
using Viv.Contracts.Abstractions.Options;
using Viv.Contracts.Models;
using Viv.Delusion;
using Viv.Fakes;
using Viv.Sandrone.Impl;

namespace Viv.Sandrone.Tests;

/// <summary>
/// JwtTokenService —— 非对称密钥（RS256）JWT 签发/验证/解析（安全相关核心路径）。
/// 密钥经 XUnitTestMagic.CreateOptions 直接构造注入，全部测试收在一个类里避免跨类并行污染。
/// TokenOptions 校验：签发/验证参数在构造时快照，ClockSkew=0 严格校验过期。
/// </summary>
public class JwtTokenServiceTests
{
    private const string Issuer = "viv-test-issuer";
    private const string Audience = "viv-test-audience";
    private const string KeyId = "k-rsa-1";

    private static readonly Lazy<(string PrivatePem, string PublicPem)> Keys = new(() =>
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    });

    private static TokenOptions SignerOptions() => new()
    {
        PrivateKey = Keys.Value.PrivatePem,
        PublicKey = Keys.Value.PublicPem,
        KeyId = KeyId,
        Issuer = Issuer,
        Audience = Audience,
        ExpireMinutes = 60,
    };

    private static TokenOptions VerifierOptions() => new()
    {
        PublicKey = Keys.Value.PublicPem,
        KeyId = KeyId,
        Issuer = Issuer,
        Audience = Audience,
        ExpireMinutes = 60,
    };

    private static JwtTokenService CreateService()
        => new(XUnitTestMagic.CreateOptions(SignerOptions()));

    private static JwtTokenService CreateVerifier()
        => new(XUnitTestMagic.CreateOptions(VerifierOptions()));

    private static string SignToken(string privatePem, string issuer, string audience, DateTime? expires = null)
    {
        var key = new RsaSecurityKey(VivJwtKeys.GetRsa(privatePem)) { KeyId = KeyId };
        var credentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
        var token = new JwtSecurityToken(issuer, audience, expires: expires ?? DateTime.UtcNow.AddMinutes(60), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public void 无密钥构造抛异常()
    {
        Assert.Throws<ArgumentNullException>(() => new JwtTokenService(XUnitTestMagic.CreateOptions(new TokenOptions())));
    }

    [Fact]
    public void 签发验证回环()
    {
        var service = CreateService();
        var token = service.GenerateToken(new TokenPayload { UserId = 42, UserName = "viv" });

        Assert.False(string.IsNullOrEmpty(token));
        Assert.True(service.ValidateToken(token));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal(SecurityAlgorithms.RsaSha256, jwt.Header.Alg);
        Assert.Equal(KeyId, jwt.Header.Kid);
    }

    [Fact]
    public void 只配公钥的验签端可验签解析但不能签发()
    {
        var token = CreateService().GenerateToken(new TokenPayload { UserId = 7, UserName = "x" });
        var verifier = CreateVerifier();

        Assert.True(verifier.ValidateToken(token));
        Assert.Equal(7, verifier.ParseToken(token)!.UserId);
        Assert.Throws<InvalidOperationException>(() => verifier.GenerateToken(new TokenPayload { UserId = 1, UserName = "x" }));
    }

    [Fact]
    public void ParseToken全字段回环()
    {
        var service = CreateService();
        var payload = new TokenPayload
        {
            UserId = 42,
            UserName = "viv",
            AppId = 1,
            SubjectId = 3,
            Roles = { "admin", "user" },
            Provider = "apex",
            SessionId = "sid-1",
            Extensions = { ["dept"] = "rnd" },
        };

        var parsed = service.ParseToken(service.GenerateToken(payload));

        Assert.Equal(42, parsed!.UserId);
        Assert.Equal("viv", parsed.UserName);
        Assert.Equal(1, parsed.AppId);
        Assert.Equal(3, parsed.SubjectId);
        Assert.Equal("apex", parsed.Provider);
        Assert.Equal("sid-1", parsed.SessionId);
        Assert.Equal(new[] { "admin", "user" }, parsed.Roles);
        Assert.Equal("rnd", parsed.Extensions["dept"]);
        // Provider/SessionId 是内置声明，不应重复落进扩展字典
        Assert.False(parsed.Extensions.ContainsKey(VivClaimTypes.Provider));
        Assert.False(parsed.Extensions.ContainsKey(VivClaimTypes.SessionId));
    }

    [Fact]
    public void 角色编码写成标准RoleClaim_IsInRole可读()
    {
        // [Authorize(Roles = "...")] 与 User.IsInRole 依赖 RoleClaimType 是 ClaimTypes.Role；
        // 换成自定义 claim 类型的话这条会静默失效（解析回环测试看不出来）
        var service = CreateService();
        var token = service.GenerateToken(new TokenPayload
        {
            UserId = 7,
            UserName = "x",
            Roles = { "org_admin", "auditor" },
        });

        var principal = new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateLifetime = true,
            IssuerSigningKey = new RsaSecurityKey(VivJwtKeys.GetRsa(Keys.Value.PublicPem)) { KeyId = KeyId },
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.Zero,
        }, out _);

        Assert.True(principal.IsInRole("org_admin"));
        Assert.True(principal.IsInRole("auditor"));
        Assert.False(principal.IsInRole("admin"));
    }

    [Fact]
    public void 缺省AppId解析为0()
    {
        var service = CreateService();
        var parsed = service.ParseToken(service.GenerateToken(new TokenPayload { UserId = 7, UserName = "x" }));

        Assert.Equal(0, parsed!.AppId);
        Assert.Equal(0, parsed.SubjectId);
        Assert.Null(parsed.Provider);
        Assert.Null(parsed.SessionId);
    }

    [Fact]
    public void 错误密钥验证失败()
    {
        var service = CreateService();
        var (otherPrivate, _) = NewRsaPem();
        var token = SignToken(otherPrivate, Issuer, Audience);

        Assert.False(service.ValidateToken(token));
    }

    [Fact]
    public void 过期Token验证失败()
    {
        var service = CreateService();
        var token = SignToken(Keys.Value.PrivatePem, Issuer, Audience, DateTime.UtcNow.AddMinutes(-5));

        Assert.False(service.ValidateToken(token));
    }

    [Fact]
    public void 错误受众验证失败()
    {
        var service = CreateService();
        var token = SignToken(Keys.Value.PrivatePem, Issuer, "other-audience");

        Assert.False(service.ValidateToken(token));
    }

    [Fact]
    public void 错误签发方验证失败()
    {
        var service = CreateService();
        var token = SignToken(Keys.Value.PrivatePem, "other-issuer", Audience);

        Assert.False(service.ValidateToken(token));
    }

    [Fact]
    public void 篡改Token验证失败()
    {
        var service = CreateService();
        var token = service.GenerateToken(new TokenPayload { UserId = 1, UserName = "a" });
        var tampered = token[..^4] + "AAAA"; // 改动签名尾部

        Assert.False(service.ValidateToken(tampered));
    }

    [Fact]
    public void 空与垃圾Token拒绝()
    {
        var service = CreateService();
        Assert.False(service.ValidateToken(""));
        Assert.False(service.ValidateToken("not-a-jwt"));
        Assert.False(service.ValidateToken(null!));
    }

    [Fact]
    public void ParseToken垃圾Token抛InvalidTokenException()
    {
        var service = CreateService();
        Assert.Throws<InvalidTokenException>(() => service.ParseToken("garbage-token"));
    }

    [Fact]
    public void GetOptions返回构造快照()
    {
        var service = CreateService();
        Assert.Equal(KeyId, service.GetOptions().KeyId);
        Assert.Equal(60, service.GetOptions().ExpireMinutes);
        Assert.Equal(Keys.Value.PublicPem, service.GetOptions().PublicKey);
    }

    private static (string PrivatePem, string PublicPem) NewRsaPem()
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }
}
