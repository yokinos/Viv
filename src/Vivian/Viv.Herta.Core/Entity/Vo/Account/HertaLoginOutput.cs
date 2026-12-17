namespace Viv.Herta.Core.Entity.Vo.Account
{
    public class HertaLoginOutput
    {
        /// <summary>登录中心签发的访问令牌，后续请求带它即可</summary>
        public string Token { get; set; } = string.Empty;

        public DateTimeOffset ExpiresAt { get; set; }

        /// <summary>刷新令牌（<c>{sessionId}.{secret}</c>），由登录中心签发</summary>
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>刷新令牌过期时刻</summary>
        public DateTimeOffset RefreshTokenExpiresAt { get; set; }

        /// <summary>登录中心会话 Id</summary>
        public string SessionId { get; set; } = string.Empty;

        public long ChatUserId { get; set; }

        public string? NickName { get; set; }

        public string? Avatar { get; set; }
    }
}
