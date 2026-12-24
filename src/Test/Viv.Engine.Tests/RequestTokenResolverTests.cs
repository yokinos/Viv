using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using Viv.Contracts;
using Viv.Contracts.Abstractions.Models;
using Viv.Contracts.Abstractions.Options;
using Viv.Delusion;
using Viv.Engine.Abstractions;
using Viv.Engine.Hosting.Power;

namespace Viv.Engine.Tests;

/// <summary>
/// RequestTokenResolver —— 网关与下游间的 x-request-token 共享密钥签名协议（P0 安全路径）。
/// 纯逻辑：HMAC-SHA256 签名 5 个 x-viv-* 头（含 holder-id）+ unix 时间戳，下游在 300s 防重放窗口内验签。
/// 密钥只取 EnvOption.InternalToken，不回落 TokenOptions.SecretKey。全部测试收在一个类里，
/// 因为 VivEngine.VivOptions 是静态共享状态，类内顺序执行可避免跨类并行污染。
/// </summary>
[Collection("VivEngineStaticState")]
public class RequestTokenResolverTests
{
    private const string Secret = "test-secret-0123456789abcdef0123456789abcdef";

    public RequestTokenResolverTests()
    {
        EngineTestEnv.ForceFallbackMode();
    }

    #region 签名 / 验签

    [Fact]
    public void SignContextHeaders_无密钥返回null()
    {
        Assert.Null(RequestTokenResolver.SignContextHeaders(new HeaderDictionary()));
    }

    [Fact]
    public void SignContextHeaders_有密钥返回冒号分隔签名()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);
        var headers = ContextHeaders();

        var token = RequestTokenResolver.SignContextHeaders(headers);

        Assert.NotNull(token);
        var sep = token!.IndexOf(':');
        Assert.True(sep > 0);
        Assert.True(long.TryParse(token.AsSpan(0, sep), out _));
    }

    [Fact]
    public void 签名验证_回环成功()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);

        Assert.True(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_篡改头失败()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);
        headers[VivRunDefine.UserIdHeader] = "999"; // 篡改

        Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_篡改holderId失败()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);
        headers[VivRunDefine.HolderIdHeader] = "forged-holder";

        Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_无token失败()
    {
        Assert.False(RequestTokenResolver.VerifySignature(ContextHeaders(), Secret));
    }

    [Fact]
    public void 签名验证_旧格式无冒号拒绝()
    {
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = "just-a-base64-sig";

        Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_超过重放窗口拒绝()
    {
        var headers = ContextHeaders();
        long oldTs = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 301;
        headers[VivRunDefine.InnerRequestTokenHeader] = oldTs + ":" + ComputeSignature(headers, Secret, oldTs);

        Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_窗口内通过()
    {
        var headers = ContextHeaders();
        long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 299;
        headers[VivRunDefine.InnerRequestTokenHeader] = ts + ":" + ComputeSignature(headers, Secret, ts);

        Assert.True(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_密钥不匹配失败()
    {
        EngineTestEnv.ForceEnvTokenMode("secret-A");
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);

        Assert.False(RequestTokenResolver.VerifySignature(headers, "secret-B"));
    }

    [Fact]
    public void 签名验证_未来时间戳拒绝()
    {
        var headers = ContextHeaders();
        long futureTs = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + VivRequestToken.MaxFutureSkewSeconds + 1;
        headers[VivRunDefine.InnerRequestTokenHeader] = futureTs + ":" + ComputeSignature(headers, Secret, futureTs);

        Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    [Fact]
    public void 签名验证_未来偏差内通过()
    {
        var headers = ContextHeaders();
        long futureTs = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + VivRequestToken.MaxFutureSkewSeconds - 1;
        headers[VivRunDefine.InnerRequestTokenHeader] = futureTs + ":" + ComputeSignature(headers, Secret, futureTs);

        Assert.True(RequestTokenResolver.VerifySignature(headers, Secret));
    }

    #endregion

    #region GetContextFromHeaders

    [Fact]
    public void GetContextFromHeaders_无密钥失败闭合不信任头()
    {
        Assert.Null(RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(ContextHeaders())));
    }

    [Fact]
    public void GetContextFromHeaders_Development逃生开关_信任身份头但不信任holderId()
    {
        EngineTestEnv.ForceUnsignedHatchMode();
        var headers = ContextHeaders();
        headers[VivRunDefine.HolderIdHeader] = "forged-holder";

        var result = RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(headers));

        Assert.NotNull(result);
        Assert.Equal(1, result!.AppId);
        Assert.Equal(3, result.SubjectId);
        Assert.Equal(2, result.UserId);
        Assert.Null(result.HolderId);
    }

    [Fact]
    public void GetContextFromHeaders_无密钥不信任holderId头()
    {
        EngineTestEnv.ForceUnsignedHatchMode();
        var headers = ContextHeaders();
        headers[VivRunDefine.HolderIdHeader] = "forged-holder";

        var result = RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(headers));

        Assert.NotNull(result);
        Assert.Null(result!.HolderId);
    }

    [Fact]
    public void GetContextFromHeaders_有密钥未签名返回null()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);

        Assert.Null(RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(ContextHeaders())));
    }

    [Fact]
    public void GetContextFromHeaders_有密钥签名后解析()
    {
        EngineTestEnv.ForceEnvTokenMode(Secret);
        var headers = ContextHeaders();
        headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);

        var result = RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(headers));

        Assert.NotNull(result);
        Assert.Equal(1, result!.AppId);
        Assert.Equal(3, result.SubjectId);
        Assert.Equal(2, result.UserId);
        Assert.Equal("holder-1", result.HolderId);
    }

    [Fact]
    public void GetContextFromHeaders_非法appId返回null()
    {
        EngineTestEnv.ForceUnsignedHatchMode();
        var headers = ContextHeaders();
        headers[VivRunDefine.AppIdHeader] = "abc";

        Assert.Null(RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(headers)));
    }

    [Fact]
    public void GetContextFromHeaders_缺userId返回null()
    {
        EngineTestEnv.ForceUnsignedHatchMode();
        var headers = ContextHeaders();
        headers.Remove(VivRunDefine.UserIdHeader);

        Assert.Null(RequestTokenResolver.GetContextFromHeaders(HttpContextFrom(headers)));
    }

    #endregion

    #region GetContextFromTokenAsync

    [Fact]
    public async Task GetContextFromTokenAsync_有效claims解析()
    {
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "2"),
                new Claim(VivClaimTypes.AppId, "1"),
                new Claim(VivClaimTypes.SubjectId, "3"),
            ], "test"))
        };

        var result = await RequestTokenResolver.GetContextFromTokenAsync(ctx);

        Assert.NotNull(result);
        Assert.Equal(1, result!.AppId);
        Assert.Equal(3, result.SubjectId);
        Assert.Equal(2, result.UserId);
    }

    [Fact]
    public async Task GetContextFromTokenAsync_未认证返回null()
    {
        var ctx = new DefaultHttpContext(); // 默认 User 未认证

        Assert.Null(await RequestTokenResolver.GetContextFromTokenAsync(ctx));
    }

    [Fact]
    public async Task GetContextFromTokenAsync_缺AppId返回null()
    {
        var ctx = new DefaultHttpContext();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "2"),
        }, "test"));

        Assert.Null(await RequestTokenResolver.GetContextFromTokenAsync(ctx));
    }

    #endregion

    #region EnvOption.InternalToken

    [Fact]
    public void InternalToken不回落SecretKey()
    {
        try
        {
            EngineTestEnv.ForceFallbackMode();

            Assert.Null(RequestTokenResolver.SignContextHeaders(ContextHeaders()));

            EngineTestEnv.ForceEnvTokenMode("env-secret");
            var headers = ContextHeaders();
            headers[VivRunDefine.InnerRequestTokenHeader] = RequestTokenResolver.SignContextHeaders(headers);

            Assert.True(RequestTokenResolver.VerifySignature(headers, "env-secret"));
            Assert.False(RequestTokenResolver.VerifySignature(headers, Secret));
        }
        finally
        {
            EngineTestEnv.ForceFallbackMode();
        }
    }

    #endregion

    #region 辅助

    private static IHeaderDictionary ContextHeaders()
    {
        return new HeaderDictionary
        {
            [VivRunDefine.AppIdHeader] = "1",
            [VivRunDefine.SubjectIdHeader] = "3",
            [VivRunDefine.UserIdHeader] = "2",
            [VivRunDefine.ServiceNameHeader] = "viv.apex.api",
            [VivRunDefine.HolderIdHeader] = "holder-1",
        };
    }

    private static DefaultHttpContext HttpContextFrom(IHeaderDictionary headers)
    {
        var ctx = new DefaultHttpContext();
        foreach (var (key, value) in headers)
        {
            ctx.Request.Headers[key] = value;
        }
        return ctx;
    }

    /// <summary>与框架 <see cref="VivRequestToken.ComputeSignature"/> 对齐，伪造任意时间戳的 token。</summary>
    private static string ComputeSignature(IHeaderDictionary headers, string secret, long timestamp)
        => VivRequestToken.ComputeSignature(
            headers[VivRunDefine.AppIdHeader].ToString(),
            headers[VivRunDefine.SubjectIdHeader].ToString(),
            headers[VivRunDefine.UserIdHeader].ToString(),
            headers[VivRunDefine.ServiceNameHeader].ToString(),
            headers[VivRunDefine.HolderIdHeader].ToString(),
            secret,
            timestamp);

    #endregion
}
