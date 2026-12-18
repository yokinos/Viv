using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Viv.Redis;

namespace Viv.Engine.HealthChecks
{
    /// <summary>
    /// Redis 连通性检查。探的是真往返（PING），不是「连接对象还在不在」——
    /// 连接对象在连接断了之后照样拿得到，拿它当判据等于永远绿。
    ///
    /// 通过 <see cref="IRedisService.PingAsync"/> 探活，不依赖任何 Redis 静态状态；
    /// 实现换（Redis / Garnet / 其它 RESP 兼容服务端）这里不用动。
    ///
    /// 打 ready 不打 live：进程活着就是活着，Redis 挂了不该让编排系统去重启它。
    /// </summary>
    public sealed class RedisHealthCheck : IHealthCheck
    {
        private readonly IRedisService _redis;

        public RedisHealthCheck(IRedisService redis)
        {
            ArgumentNullException.ThrowIfNull(redis);
            _redis = redis;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                await _redis.PingAsync().ConfigureAwait(false);
                return HealthCheckResult.Healthy();
            }
            catch (Exception ex)
            {
                // 配置没初始化、连不上、Ping 超时都从这儿出去。健康检查的角色就是「说结论」，
                // 所以不往外抛 —— 抛出去会让整个 /health 变成 500，反而看不出是哪一项挂了
                return HealthCheckResult.Unhealthy("Redis 不可达", ex);
            }
        }
    }
}
