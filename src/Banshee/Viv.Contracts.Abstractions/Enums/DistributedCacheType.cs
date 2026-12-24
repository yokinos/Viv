using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Abstractions.Enums
{
    /// <summary>
    /// 分布式缓存类型。Redis 与 Garnet 都是 RESP 兼容服务端，共用 IRedisService/RedisService 的实现与连接栈；
    /// 差别只在服务端部署（Garnet 需 --lua、--max-databases ≥ MaxDbIndex + 1，无 Sentinel）。
    /// </summary>
    public enum DistributedCacheType
    {
        None = 0,

        Redis = 1,

        Garnet = 2
    }
}
