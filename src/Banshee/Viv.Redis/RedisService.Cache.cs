using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Viv.Delusion.Extension;

#nullable disable warnings
#nullable enable annotations
namespace Viv.Redis
{
    public partial class RedisService
    {
        #region 基础字符串操作

        public bool Add(string key, object value, TimeSpan expire)
        {
            if (value == null) return false;
            return ExecuteRedis(key, x => x.StringSet(key, value.ToJson(), expire));
        }

        public async Task<bool> AddAsync(string key, object value, TimeSpan expire)
        {
            if (value == null) return false;
            return await ExecuteRedisAsync(key, async x => await x.StringSetAsync(key, value.ToJson(), expire).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public bool Exist(string key)
        {
            return ExecuteRedis(key, x => x.KeyExists(key));
        }

        public async Task<bool> ExistAsync(string key)
        {
            return await ExecuteRedisAsync(key, async x => await x.KeyExistsAsync(key).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public long Increment(string key, long value = 1)
        {
            return ExecuteRedis(key, x => x.StringIncrement(key, value));
        }

        public async Task<long> IncrementAsync(string key, long value = 1)
        {
            return await ExecuteRedisAsync(key, async x => await x.StringIncrementAsync(key, value).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public object Get(string key)
        {
            return ExecuteRedis(key, x => x.StringGet(key));
        }

        [return: MaybeNull]
        public T Get<T>(string key)
        {
            return ExecuteRedis(key, x =>
            {
                var value = x.StringGet(key);
                if (value.IsNull) return default;
                return ReadRedis<T>(value);
            });
        }

        public async Task<object> GetAsync(string key)
        {
            return await ExecuteRedisAsync(key, async x => await x.StringGetAsync(key).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public async Task<T> GetAsync<T>(string key)
        {
            return await ExecuteRedisAsync(key, async x =>
            {
                var value = await x.StringGetAsync(key).ConfigureAwait(false);
                if (value.IsNull) return default;
                return ReadRedis<T>(value);
            }).ConfigureAwait(false);
        }

        public async Task<List<string?>> GetManyAsync(IReadOnlyList<string> keys)
        {
            if (keys.Count == 0) return [];

            var distinct = keys.Distinct().ToList();

            // 按 Db 分组走批量 MGET；键落到不同 Db 时每组一条，总次数 = Db 数
            var groups = await ExecuteRedisAsync(distinct, async (db, redisKeys) =>
            {
                var values = await db.StringGetAsync(redisKeys).ConfigureAwait(false);
                var map = new Dictionary<string, string?>(redisKeys.Length);
                for (var i = 0; i < redisKeys.Length; i++)
                {
                    map[redisKeys[i].ToString()] = values[i].IsNull ? null : values[i].ToString();
                }

                return map;
            }).ConfigureAwait(false);

            var merged = new Dictionary<string, string?>(distinct.Count);
            foreach (var group in groups)
            {
                foreach (var kv in group)
                {
                    merged[kv.Key] = kv.Value;
                }
            }

            return keys.Select(k => merged.GetValueOrDefault(k)).ToList();
        }

        #endregion

        #region 过期时间操作

        public bool DelayExpire(string key, TimeSpan delayTime)
        {
            return ExecuteRedis(key, x =>
            {
                var expire = x.KeyExpireTime(key);
                if (expire != null)
                {
                    return x.KeyExpire(key, expire.Value + delayTime);
                }
                return false;
            });
        }

        public async Task<bool> DelayExpireAsync(string key, TimeSpan delayTime)
        {
            return await ExecuteRedisAsync(key, async x =>
            {
                var expire = await x.KeyExpireTimeAsync(key).ConfigureAwait(false);
                if (expire != null)
                {
                    return await x.KeyExpireAsync(key, expire.Value + delayTime).ConfigureAwait(false);
                }
                return false;
            }).ConfigureAwait(false);
        }

        public bool SetKeyExpire(string key, TimeSpan expire)
        {
            if (expire <= TimeSpan.Zero) return false;
            return ExecuteRedis(key, x => x.KeyExpire(key, expire));
        }

        public async Task<bool> SetKeyExpireAsync(string key, TimeSpan expire)
        {
            if (expire <= TimeSpan.Zero) return false;
            return await ExecuteRedisAsync(key, async x => await x.KeyExpireAsync(key, expire).ConfigureAwait(false)).ConfigureAwait(false);
        }

        #endregion

        #region 删除操作

        public bool Remove(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return ExecuteRedis(key, x => x.KeyDelete(key));
        }

        public long Remove(List<string> keyList)
        {
            var list = ExecuteRedis(keyList, (x, keys) => x.KeyDelete(keys));
            return list.Sum();
        }

        public async Task<bool> RemoveAsync(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return await ExecuteRedisAsync(key, async x => await x.KeyDeleteAsync(key).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public async Task<long> RemoveAsync(List<string> keyList)
        {
            var list = await ExecuteRedisAsync(keyList, async (x, keys) => await x.KeyDeleteAsync(keys).ConfigureAwait(false)).ConfigureAwait(false);
            return list.Sum();
        }

        #endregion
    }
}
