using System;
using System.Collections.Generic;
using System.Text;
using Viv.Contracts.Abstractions.Enums;
using Viv.Redis;

#nullable disable
namespace Viv.Engine.Options
{
    /// <summary>
    /// 缓存配置
    /// </summary>
    public record VivCacheOptions
    {
        /// <summary>
        /// 总开关。<c>false</c> = 缓存与分布式锁都不装：<c>IRedisService</c>、<c>IDistributedLock</c> 解析不到，
        /// 标了 <c>[VivDistributedLock]</c> 的类型也不会注册代理。
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 分布式缓存类型
        /// </summary>
        public DistributedCacheType CacheProviderType { get; set; }

        /// <summary>
        /// RESP 兼容缓存连接配置（Redis / Garnet 共用）
        /// </summary>
        public RedisOptions RedisOptions { get; set; }

        /// <summary>
        /// 是否启用内存缓存
        /// <see cref="Contracts.Abstractions.IMemoryCacheService"/>
        /// </summary>
        public bool IsEnableMemoryCache { get; set; } = true;
    }
}
