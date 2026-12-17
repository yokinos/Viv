namespace Viv.SignGate.Core.Sessions
{
    /// <summary>
    /// 登录会话快照（Redis 持久化）。只保存刷新/注销与重新签发访问令牌所需的最小身份字段，
    /// 不存业务资料；<see cref="RefreshTokenHash"/> 只存哈希，明文刷新令牌只回给客户端。
    /// </summary>
    public sealed class SignGateSession
    {
        public string SessionId { get; set; } = string.Empty;

        public string Provider { get; set; } = string.Empty;

        public int UserType { get; set; }

        public long UserId { get; set; }

        public long AppId { get; set; }

        public long SubjectId { get; set; }

        public string UserName { get; set; } = string.Empty;

        public List<string> Roles { get; set; } = [];

        public string RefreshTokenHash { get; set; } = string.Empty;

        public DateTimeOffset RefreshTokenExpiresAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }
    }

    /// <summary>会话存储端口：MVP 用 Redis 实现，测试用内存替身。</summary>
    public interface ISignGateSessionStore
    {
        Task SaveAsync(SignGateSession session, CancellationToken cancellationToken = default);

        Task<SignGateSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 原子轮换刷新令牌哈希：当前哈希必须仍等于 <paramref name="expectedHash"/> 且会话未过期，
        /// 才写入新哈希/新过期时间并返回 true；并发刷新只有一方成功。
        /// </summary>
        Task<bool> TryRotateRefreshAsync(
            string sessionId,
            string expectedHash,
            string newHash,
            DateTimeOffset newExpiresAt,
            CancellationToken cancellationToken = default);

        /// <summary>吊销会话（删除存储项）。返回是否确实删掉了一个键。</summary>
        Task<bool> RevokeAsync(string sessionId, CancellationToken cancellationToken = default);
    }
}
