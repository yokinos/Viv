using StackExchange.Redis;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Viv.Redis.DbAllocator;

namespace Viv.Redis
{
    /// <summary>
    /// 键 → 数据库路由：<see cref="IDbAllocator"/> 算出 DB 下标，再从进程级连接取 <see cref="IDatabase"/>。
    /// 集群模式强制 DB 0（Redis 集群不支持多 DB），其余回落到 <see cref="RedisOptions.DefaultDatabase"/>。
    /// </summary>
    internal sealed class RedisKeyRouter
    {
        private readonly RedisOptions _options;
        private readonly RedisConnectionProvider _connectionProvider;
        private readonly IDbAllocator _dbAllocator;

        public RedisKeyRouter(RedisOptions options, RedisConnectionProvider connectionProvider, IDbAllocator dbAllocator)
        {
            _options = options;
            _connectionProvider = connectionProvider;
            _dbAllocator = dbAllocator;
        }

        public Task<IDatabase> GetDatabaseAsync(string key)
        {
            var dbIndex = _dbAllocator.AllocateDbIndex(key, _options.MaxDbIndex);
            return GetDatabaseAsync(dbIndex);
        }

        public async Task<IDatabase> GetDatabaseAsync(int? dbNumber = null)
        {
            if (_options.RedisMode == RedisMode.Cluster)
            {
                // 集群模式下只能使用 0 号库
                dbNumber = 0;
            }

            var connection = await _connectionProvider.GetConnectionAsync().ConfigureAwait(false);
            return connection.GetDatabase(dbNumber ?? _options.DefaultDatabase);
        }

        /// <summary>同步取库（仅 ExecuteRedis 批量同步路径使用）。</summary>
        public IDatabase GetDatabase(int? dbNumber = null)
            => GetDatabaseAsync(dbNumber).GetAwaiter().GetResult();

        public Dictionary<int, RedisKey[]> AllocateGroupDbIndex(List<string> keyList)
            => _dbAllocator.AllocateGroupDbIndex(keyList, _options.MaxDbIndex);
    }
}
