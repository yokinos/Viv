using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Enums
{
    /// <summary>
    /// 分布式缓存类型
    /// </summary>
    public enum DistributedCacheType
    {
        None = 0,
        
        Redis = 1,

        Garnet = 2
    }
}
