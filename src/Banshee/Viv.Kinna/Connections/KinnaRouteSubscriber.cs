using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Viv.Kinna.Dispatch;
using Viv.Kinna.Ports;
using Viv.Log;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 跨副本定向推送的订阅端。订阅本实例频道与广播频道，收到指令串行交给
    /// <see cref="KinnaPushExecutor{THub}"/> 在本地连接表上执行。
    ///
    /// <para>没注册 <see cref="IKinnaRouteBus{THub}"/> 时整体空转：推送退回旧的「每副本消费、
    /// 本地过滤」路径（分发器只有在目录和通道都注入时才启用定向路由）。</para>
    ///
    /// <para>串行是必要的：Redis 接收线程会并发回调，若直接并发执行，同一连接的多条推送
    /// 顺序会乱，唤醒原生写队列也一样；先入队、单读者跑，回调线程只 TryWrite。</para>
    /// </summary>
    public sealed class KinnaRouteSubscriber<THub> : BackgroundService where THub : Hub
    {
        private const int QueueCapacity = 2048;

        private static readonly string HubName = typeof(THub).Name;

        private readonly IKinnaRouteBus<THub>? _bus;
        private readonly KinnaPushExecutor<THub>? _executor;
        private readonly ILoggerContract _logger;

        public KinnaRouteSubscriber(
            ILoggerContract logger,
            IKinnaRouteBus<THub>? bus = null,
            KinnaPushExecutor<THub>? executor = null)
        {
            _logger = logger;
            _bus = bus;
            _executor = executor;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (_bus == null || _executor == null)
            {
                _logger.Info($"[{HubName}] 未注册 IKinnaRouteBus<{HubName}>，跨副本定向推送未启用（推送按各副本本地过滤）");
                return;
            }

            var queue = Channel.CreateBounded<KinnaRouteCommand>(new BoundedChannelOptions(QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });

            IDisposable? subscription = null;
            try
            {
                subscription = _bus.Subscribe(command =>
                {
                    if (!queue.Writer.TryWrite(command))
                    {
                        _logger.Warning(
                            $"[{HubName}] 跨副本推送指令队列已满，已丢弃: kind={command.TargetKind} " +
                            $"subject={command.SubjectId} user={command.UserId} group={command.GroupId}");
                    }

                    return Task.CompletedTask;
                });

                _logger.Info($"[{HubName}] 跨副本定向推送已订阅，本实例 {_bus.InstanceId}");

                while (await queue.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
                {
                    while (queue.Reader.TryRead(out var command))
                    {
                        try
                        {
                            await _executor.ExecuteAsync(command, stoppingToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            // 一条失败不能退出循环，否则之后所有推送都收不到
                            _logger.Error(
                                $"[{HubName}] 执行跨副本推送失败: kind={command.TargetKind} subject={command.SubjectId} " +
                                $"user={command.UserId} group={command.GroupId}", ex);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            finally
            {
                subscription?.Dispose();
            }
        }
    }
}
