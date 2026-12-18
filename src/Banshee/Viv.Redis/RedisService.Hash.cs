using System.Collections.Generic;
using System.Threading.Tasks;
using Viv.Delusion.Extension;

#nullable disable warnings
#nullable enable annotations
namespace Viv.Redis
{
    public partial class RedisService
    {
        #region Hash操作

        public bool HashExist(string key, string field)
        {
            return ExecuteRedis(key, x => x.HashExists(key, field));
        }

        public async Task<bool> HashExistAsync(string key, string field)
        {
            return await ExecuteRedisAsync(key, async x => await x.HashExistsAsync(key, field).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public T HashGet<T>(string key, string field)
        {
            return ExecuteRedis(key, x =>
            {
                var hashValue = x.HashGet(key, field);
                if (hashValue.IsNull) return default;
                return ReadRedis<T>(hashValue);
            });
        }

        public async Task<T> HashGetAsync<T>(string key, string field)
        {
            return await ExecuteRedisAsync(key, async x =>
            {
                var hashValue = await x.HashGetAsync(key, field).ConfigureAwait(false);
                if (hashValue.IsNull) return default;
                return ReadRedis<T>(hashValue);
            }).ConfigureAwait(false);
        }

        public Dictionary<string, T> HashGetAll<T>(string key)
        {
            return ExecuteRedis(key, x => x.HashGetAll(key).ToDictionary(x => x.Name.ToString(), x => ReadRedis<T>(x.Value)));
        }

        public async Task<Dictionary<string, T>> HashGetAllAsync<T>(string key)
        {
            return await ExecuteRedisAsync(key, async x =>
            {
                var entries = await x.HashGetAllAsync(key).ConfigureAwait(false);
                return entries.ToDictionary(e => e.Name.ToString(), e => ReadRedis<T>(e.Value));
            }).ConfigureAwait(false);
        }

        public bool HashSet(string key, string field, object value)
        {
            if (value == null) return false;
            var redisValue = value.ToJson();
            return ExecuteRedis(key, x => x.HashSet(key, field, redisValue));
        }

        public async Task<bool> HashSetAsync(string key, string field, object value)
        {
            if (value == null) return false;
            var redisValue = value.ToJson();
            return await ExecuteRedisAsync(key, async x => await x.HashSetAsync(key, field, redisValue).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public long HashRemove(string key, params string[] fields)
        {
            if (fields == null || fields.Length == 0) return 0;
            var redisFields = System.Array.ConvertAll(fields, f => (StackExchange.Redis.RedisValue)f);
            return ExecuteRedis(key, x => x.HashDelete(key, redisFields));
        }

        public async Task<long> HashRemoveAsync(string key, params string[] fields)
        {
            if (fields == null || fields.Length == 0) return 0;
            var redisFields = System.Array.ConvertAll(fields, f => (StackExchange.Redis.RedisValue)f);
            return await ExecuteRedisAsync(key, async x => await x.HashDeleteAsync(key, redisFields).ConfigureAwait(false)).ConfigureAwait(false);
        }

        #endregion
    }
}
