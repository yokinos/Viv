using Viv.SignGate.Proxy.Contracts;

namespace Viv.SignGate.Core.Service
{
    /// <summary>
    /// 登录中心令牌服务端口：内部签发、刷新、注销。仅签发 token 与会话，不碰账号库与业务权限。
    /// </summary>
    public interface ISignGateTokenService
    {
        /// <summary>
        /// 为已由 provider 校验通过的身份签发访问令牌与会话。
        /// <paramref name="callerService"/> 是内部签名校验通过的调用方服务名；
        /// 必须出现在该 provider 的 <c>CallerServices</c> 白名单里。
        /// </summary>
        Task<SignGateResult<SignGateTokenOutput>> MintAsync(
            MintTokenRequest request,
            string callerService,
            CancellationToken cancellationToken = default);

        /// <summary>用刷新令牌换取新访问令牌并轮换刷新令牌。失败返回统一提示，不区分原因。</summary>
        Task<SignGateResult<SignGateTokenOutput>> RefreshAsync(
            string? refreshToken,
            CancellationToken cancellationToken = default);

        /// <summary>吊销刷新令牌所在会话；返回是否命中有效会话。</summary>
        Task<bool> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);
    }
}
