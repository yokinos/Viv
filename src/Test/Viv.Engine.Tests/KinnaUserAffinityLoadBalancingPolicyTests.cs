using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Viv.Contracts.Abstractions.Models;
using Viv.Engine.Gateway.LoadBalancing;

namespace Viv.Engine.Tests;

/// <summary>
/// 网关长连接亲和策略 —— 同一用户的多个 App 按 (SubjectId, UserId) 稳定落到同一目标，匿名/非 /ws 退回轮询。
/// </summary>
public class KinnaUserAffinityLoadBalancingPolicyTests
{
    [Fact]
    public void 稳定哈希_同一key每次结果一致且落在范围内()
    {
        const int count = 4;
        var first = KinnaUserAffinityLoadBalancingPolicy.PickIndex(count, "7:42");

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(first, KinnaUserAffinityLoadBalancingPolicy.PickIndex(count, "7:42"));
        }

        Assert.InRange(first, 0, count - 1);
    }

    [Fact]
    public void 稳定哈希_不同key能分散到不同目标()
    {
        var indexes = Enumerable.Range(1, 100)
            .Select(userId => KinnaUserAffinityLoadBalancingPolicy.PickIndex(4, $"7:{userId}"))
            .Distinct()
            .Count();

        Assert.Equal(4, indexes);
    }

    [Fact]
    public void 认证用户_解析为SubjectId和UserId的组合()
    {
        var claims = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "42"),
            new Claim(VivClaimTypes.SubjectId, "7")
        ], "test"));

        Assert.Equal("7:42", KinnaUserAffinityLoadBalancingPolicy.ResolveUserKey(claims));
    }

    [Fact]
    public void 未认证或缺SubjectId_返回null()
    {
        Assert.Null(KinnaUserAffinityLoadBalancingPolicy.ResolveUserKey(null));
        Assert.Null(KinnaUserAffinityLoadBalancingPolicy.ResolveUserKey(new ClaimsPrincipal(new ClaimsIdentity())));

        var missingSubject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "42")], "test"));
        Assert.Null(KinnaUserAffinityLoadBalancingPolicy.ResolveUserKey(missingSubject));

        var nonPositive = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "42"),
                new Claim(VivClaimTypes.SubjectId, "0")
            ], "test"));
        Assert.Null(KinnaUserAffinityLoadBalancingPolicy.ResolveUserKey(nonPositive));
    }

    [Fact]
    public void 只对ws前缀视为长连接路径()
    {
        Assert.True(KinnaUserAffinityLoadBalancingPolicy.IsLongConnectionPath(new PathString("/ws/hertalink/chat-ws")));
        Assert.True(KinnaUserAffinityLoadBalancingPolicy.IsLongConnectionPath(new PathString("/WS/hertalink/kinna/negotiate")));
        Assert.False(KinnaUserAffinityLoadBalancingPolicy.IsLongConnectionPath(new PathString("/hertalink/api/chat")));
        Assert.False(KinnaUserAffinityLoadBalancingPolicy.IsLongConnectionPath(new PathString("/wsx")));
    }

    [Fact]
    public void 策略名与网关路由配置一致()
    {
        // route builder 里写进 ClusterConfig.LoadBalancingPolicy 的必须是这个名字，否则 YARP 找不到策略
        Assert.Equal("VivKinnaUserAffinity", KinnaUserAffinityLoadBalancingPolicy.PolicyName);
    }
}
