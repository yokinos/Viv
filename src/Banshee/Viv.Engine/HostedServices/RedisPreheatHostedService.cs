using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Threading;
using System.Threading.Tasks;
using Viv.Contracts.Abstractions;
using Viv.Log;
using Viv.Redis;

namespace Viv.Engine.HostedServices
{
    /// <summary>
    /// Redis 预热：启动时解析一次 <see cref="IRedisService"/> 并 PING，让连接与配置校验提前发生。
    ///
    /// 起因：/health 的 <see cref="HealthChecks.RedisHealthCheck"/> 如果恰好在进程刚起、还没人碰过缓存时
    /// 先跑，会撞上「配置未初始化 / 首次建连超时」的假故障，/health 一开机就报 Redis 不可达。
    ///
    /// 接在 RegisterCache 里（RESP 兼容缓存被选为提供者时才注册）：那里正是 IRedisService 的注册点，
    /// 该开缓存（Redis / Garnet）的宿主一定会走到，和 /health 挂 redis 检查的条件也是同一个。
    ///
    /// 拿不到 Redis 一律只记日志：Redis 只是配置传播的加速器，它不可用不该让宿主起不来，
    /// 结论由健康检查自己说。真连一次放后台做，免得连接超时把启动卡住。
    /// </summary>
    public sealed class RedisPreheatHostedService : IHostedService
    {
        private readonly IServiceProvider _provider;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="provider">根容器：预热要在宿主启动期就能解析 IRedisService</param>
        public RedisPreheatHostedService(IServiceProvider provider)
        {
            _provider = provider;
        }

        /// <summary>
        /// 启动时把连接建起来并 PING 一次；任何异常都吞掉，只记日志
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        public Task StartAsync(CancellationToken cancellationToken)
        {
            // 日志是可选依赖：没配 LogOption 的宿主根本没有 ILoggerContract，这里不能因此起不来
            var logger = _provider.GetService(typeof(ILoggerContract)) as ILoggerContract;

            try
            {
                if (_provider.GetService(typeof(IRedisService)) is not IRedisService redis)
                {
                    logger?.Info("未注册 IRedisService，跳过 Redis 预热");
                    return Task.CompletedTask;
                }

                _ = WarmUpAsync(redis, logger);
            }
            catch (Exception ex)
            {
                logger?.Warning("Redis 预热失败（配置非法或依赖缺失），/health 的 redis 项会如实报出来：{0}", ex.Message);
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// 无需释放
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>
        /// 把连接建起来并 PING 一次，异常只记日志 —— 观测不到就退化成"第一次用的时候再连"
        /// </summary>
        private static async Task WarmUpAsync(IRedisService redis, ILoggerContract? logger)
        {
            try
            {
                await redis.PingAsync().ConfigureAwait(false);
                logger?.Info("Redis 预热完成");
            }
            catch (Exception ex)
            {
                logger?.Warning("Redis 预热连接失败，/health 的 redis 项会如实报出来：{0}", ex.Message);
            }
        }
    }
}
