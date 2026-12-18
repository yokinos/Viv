using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Viv.Delusion.Extension;
using Viv.Log;
using Viv.Redis.DbAllocator;

#nullable disable warnings
#nullable enable annotations
namespace Viv.Redis
{
    /// <summary>
    /// Redis 业务操作实现类（RESP 兼容服务端：Redis / Valkey / Garnet 等）
    /// 继承 VivRedis 复用连接管理和通用执行逻辑，实现 IRedisService 接口规范
    /// 核心特性：
    /// 1. 自动序列化/反序列化（ToJson/As）；
    /// 2. 内置空值校验、异常捕获；
    /// 3. 支持同步/异步双版本方法；
    /// 4. 分布式锁基于Lua脚本保证原子性，并支持自动续期；
    /// 5. 批量操作按Db分组执行，提升性能。
    /// </summary>
    public partial class RedisService : VivRedis, IRedisService
    {
        /// <summary>
        /// 不依赖 key 的命令（PING、UNSUBSCRIBE ALL）走 ExecuteRedis* 时占位用的路由键，
        /// 避免空 key 被入口直接短路。
        /// </summary>
        private const string NoKey = "__viv_no_key__";

        public RedisService(ILoggerContract logger, IOptions<RedisOptions> options, RedisConnectionProvider connectionProvider, IDbAllocator dbAllocator)
            : base(logger, options.Value, connectionProvider, dbAllocator)
        {
        }

        /// <summary>
        /// 反序列化 RedisValue → T。
        /// 写侧统一 value.ToJson()（string 存原文、其他类型存 JSON 文本），
        /// 读侧必须先取文本（value.ToString()）再 As&lt;T&gt;()：直接 value.As&lt;T&gt;() 会让
        /// SafeMapper.TryConvert 对 RedisValue 结构体调用 JsonConvert.SerializeObject，得到垃圾数据。
        /// string 目标由 TryConvert 的 source is T 直接命中，复杂类型落到 DeserializeObject(string.ToJson())，都正确。
        /// </summary>
        [return: MaybeNull]
        private static T ReadRedis<T>(RedisValue value)
        {
            return value.ToString().As<T>();
        }

        /// <inheritdoc />
        public async Task<bool> PingAsync()
        {
            return await ExecuteRedisAsync(NoKey, async x =>
            {
                await x.PingAsync().ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<ScriptResult> ExecuteScriptAsync(string script, string key, params object?[] args)
        {
            var values = args.Select(x => (RedisValue)(x is null ? string.Empty : x.ToString()!)).ToArray();

            var result = await ExecuteRedisAsync(key, x => x.ScriptEvaluateAsync(script, [key], values)).ConfigureAwait(false);
            return new ScriptResult(result);
        }
    }
}
