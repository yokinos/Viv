using System.Security.Cryptography;
using System.Text;
using Viv.Contracts.Abstractions;
using Viv.Redis;
using Viv.SignGate.Core.Sessions;

namespace Viv.SignGate.Core.Sessions
{
    /// <summary>
    /// Redis 会话存储。键 <c>signgate:session:{sessionId}</c>，TTL 跟随刷新令牌过期时间。
    /// 刷新轮换用分布式锁串行化（跨副本也只允许一个旧刷新令牌换出新令牌）。
    /// </summary>
    public sealed class RedisSignGateSessionStore : ISignGateSessionStore
    {
        private const string KeyPrefix = "signgate:session:";
        private const string RotateLockPrefix = "signgate:rotate:";
        private static readonly TimeSpan RotateLockExpire = TimeSpan.FromSeconds(10);

        private readonly IRedisService _redis;
        private readonly IDistributedLock _locks;
        private readonly TimeProvider _time;

        public RedisSignGateSessionStore(IRedisService redis, IDistributedLock locks, TimeProvider? timeProvider = null)
        {
            _redis = redis;
            _locks = locks;
            _time = timeProvider ?? TimeProvider.System;
        }

        public Task SaveAsync(SignGateSession session, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(session);
            var ttl = session.RefreshTokenExpiresAt - _time.GetUtcNow();
            if (ttl <= TimeSpan.Zero) return Task.CompletedTask;
            return SaveCoreAsync(session, ttl);
        }

        public async Task<SignGateSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return null;
            return await _redis.GetAsync<SignGateSession>(Key(sessionId)).ConfigureAwait(false);
        }

        public async Task<bool> TryRotateRefreshAsync(
            string sessionId,
            string expectedHash,
            string newHash,
            DateTimeOffset newExpiresAt,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return false;

            var holder = Guid.NewGuid().ToString("N");
            var lockKey = RotateLockPrefix + sessionId;
            if (!await _locks.AcquireLockAsync(lockKey, RotateLockExpire, holder, isReentrant: false).ConfigureAwait(false))
            {
                return false;
            }

            try
            {
                var session = await GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
                if (session is null) return false;

                var now = _time.GetUtcNow();
                if (session.RefreshTokenExpiresAt <= now) return false;
                if (!FixedTimeEquals(session.RefreshTokenHash, expectedHash)) return false;

                var ttl = newExpiresAt - now;
                if (ttl <= TimeSpan.Zero) return false;

                session.RefreshTokenHash = newHash;
                session.RefreshTokenExpiresAt = newExpiresAt;
                session.UpdatedAt = now;
                await SaveCoreAsync(session, ttl).ConfigureAwait(false);
                return true;
            }
            finally
            {
                try
                {
                    await _locks.ReleaseLockAsync(lockKey, holder, isReentrant: false).ConfigureAwait(false);
                }
                catch
                {
                    // 释放失败交给锁过期兜底；不能盖掉轮换结果
                }
            }
        }

        public async Task<bool> RevokeAsync(string sessionId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return false;
            return await _redis.RemoveAsync(Key(sessionId)).ConfigureAwait(false);
        }

        private async Task SaveCoreAsync(SignGateSession session, TimeSpan ttl)
        {
            var saved = await _redis.AddAsync(Key(session.SessionId), session, ttl).ConfigureAwait(false);
            if (!saved)
            {
                throw new InvalidOperationException($"写入登录会话失败：{session.SessionId}");
            }
        }

        private static string Key(string sessionId) => KeyPrefix + sessionId;

        internal static bool FixedTimeEquals(string? left, string? right)
        {
            if (left is null || right is null) return false;
            var a = Encoding.UTF8.GetBytes(left);
            var b = Encoding.UTF8.GetBytes(right);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
    }
}
