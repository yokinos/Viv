using StackExchange.Redis;
using System;

namespace Viv.Redis
{
    /// <summary>
    /// Lua 脚本返回值。对外屏蔽 <c>StackExchange.Redis</c> 的 <see cref="RedisResult"/>，
    /// 只暴露仓库实际使用的三种形态：长期缓存/限流的水位或计数、字符串、字符串数组。
    ///
    /// 仅由 <see cref="IRedisService.ExecuteScriptAsync"/> 产出。
    /// </summary>
    public readonly struct ScriptResult
    {
        private readonly RedisResult _value;

        internal ScriptResult(RedisResult value)
        {
            _value = value;
        }

        /// <summary>脚本返回空（Redis nil）。</summary>
        public bool IsNull => _value.IsNull;

        /// <summary>返回值是不是数组（RESP 数组）。</summary>
        public bool IsArray => !IsNull && _value.Resp2Type == ResultType.Array;

        /// <summary>按整数取值（Lua 返回 number / string 数字均可）。非数字会抛。</summary>
        public long AsLong() => (long)_value;

        /// <summary>按整数取值，空值返回 null。</summary>
        public long? AsLongOrNull() => IsNull ? null : (long)_value;

        /// <summary>按字符串取值，空值返回 null。</summary>
        public string? AsString() => IsNull ? null : (string?)_value;

        /// <summary>按字符串数组取值；不是数组时抛 <see cref="InvalidOperationException"/>。</summary>
        public string?[] AsStringArray()
        {
            if (!IsArray)
            {
                throw new InvalidOperationException($"脚本返回值不是数组（Resp2Type={_value.Resp2Type}）");
            }

            var values = (RedisResult[]?)_value ?? [];
            var result = new string?[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                result[i] = values[i].IsNull ? null : (string?)values[i];
            }

            return result;
        }
    }
}
