using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Enums;
using Viv.Contracts.Attributes;
using Viv.Herta.Link.Hubs;
using Viv.Kinna.Ports;
using Viv.Log;
using Viv.Redis;

namespace Viv.Herta.Link.Adapters
{
    /// <summary>
    /// 定向推送的路由目录：Redis 字符串 + TTL。key 带 Hub 名，值是本进程的 <c>InstanceId</c>（原始字符串）。
    ///
    /// <para>只当索引：登记失败不阻断连接（协调器只记 Warning），查询失败向上抛由分发器按
    /// 「推送失败」处理（消费端不重投，靠客户端 Resync 补齐）。TTL 由协调器在心跳时续期，
    /// 进程崩溃后靠它自然过期。</para>
    ///
    /// <para>续期/释放走 Lua：先比对当前值再写/删，保证旧实例不会把已迁到其它实例的用户抢回来，
    /// 也不会误删新实例刚写下的登记。</para>
    /// </summary>
    [VivDependency(Lifetime = DependencyLifetime.Singleton)]
    public sealed class RedisKinnaRouteDirectory : IKinnaRouteDirectory<ChatHub>, IVivDependency
    {
        private const string KeyPrefix = "kinna:route:ChatHub:";

        /// <summary>仅当当前值是自己（或键不存在）才续期；ARGV[1]=instanceId，ARGV[2]=ttl 毫秒</summary>
        private const string RenewScript = @"
            local current = redis.call('GET', KEYS[1])
            if not current or current == ARGV[1] then
                redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
                return 1
            end
            return 0";

        /// <summary>仅当当前值是自己才删除；ARGV[1]=instanceId</summary>
        private const string RemoveScript = @"
            if redis.call('GET', KEYS[1]) == ARGV[1] then
                return redis.call('DEL', KEYS[1])
            end
            return 0";

        private readonly IRedisService _redis;
        private readonly ILoggerContract _logger;

        public RedisKinnaRouteDirectory(IRedisService redis, ILoggerContract logger)
        {
            _redis = redis;
            _logger = logger;
        }

        public Task SetOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userKey) || string.IsNullOrWhiteSpace(instanceId))
            {
                return Task.CompletedTask;
            }

            return _redis.AddAsync(KeyPrefix + userKey, instanceId, Normalize(ttl));
        }

        public async Task<bool> RenewOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userKey) || string.IsNullOrWhiteSpace(instanceId))
            {
                return false;
            }

            var ttlMs = Math.Max(1L, (long)Normalize(ttl).TotalMilliseconds);
            var result = await _redis
                .ExecuteScriptAsync(RenewScript, KeyPrefix + userKey, instanceId, ttlMs)
                .ConfigureAwait(false);

            return result.AsLong() == 1;
        }

        public async Task<string?> GetOwnerAsync(string userKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userKey))
            {
                return null;
            }

            var owner = await _redis.GetAsync<string>(KeyPrefix + userKey).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(owner) ? null : owner;
        }

        public async Task RemoveOwnerAsync(string userKey, string instanceId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userKey) || string.IsNullOrWhiteSpace(instanceId))
            {
                return;
            }

            var key = KeyPrefix + userKey;
            try
            {
                // 比对与删除必须原子：GET→DEL 两步之间用户可能刚重连到别的实例并写下了新 owner
                await _redis.ExecuteScriptAsync(RemoveScript, key, instanceId).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 释放失败靠 TTL 兜底，不抛给调用方（注销流程不能被 Redis 拖住）
                _logger.Debug($"[kinna] 释放路由目录失败（等 TTL 过期）: key={key} {ex.Message}");
            }
        }

        private static TimeSpan Normalize(TimeSpan ttl) => ttl > TimeSpan.Zero ? ttl : TimeSpan.FromSeconds(60);
    }
}
