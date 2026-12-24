using System.Threading.Channels;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Enums;
using Viv.Contracts.Attributes;
using Viv.Herta.Link.Hubs;
using Viv.Kinna.Ports;
using Viv.Log;
using Viv.Redis;

namespace Viv.Herta.Link.Adapters
{
    /// <summary>
    /// 跨副本定向推送的 Redis pub/sub 实现。与踢人总线分开频道：
    /// 踢人是低频管理指令、要求先于一切；推送是高频数据面，混在一起会互相拖累。
    ///
    /// <para>频道按 Hub 与实例分开：单播走 <c>inst:{instanceId}</c>，广播走 <c>all</c>。
    /// 不持久化 —— 丢一条由客户端重连后的 Resync 从业务库补拉；Redis 抖动时发布抛错，
    /// 分发器返回 Failed，由消费流程按既有语义处理。</para>
    /// </summary>
    [VivDependency(Lifetime = DependencyLifetime.Singleton)]
    public sealed class RedisKinnaRouteBus : IKinnaRouteBus<ChatHub>, IVivDependency
    {
        private const string ChannelPrefix = "kinna:route:ChatHub:";
        private const string BroadcastChannel = ChannelPrefix + "all";

        /// <summary>进程级实例 Id：与踢人总线一样不能放实例字段，否则每次解析都变一个</summary>
        private static readonly string ProcessInstanceId =
            $"{Environment.MachineName}-{Guid.NewGuid():N}"[..24];

        private readonly IRedisService _redis;
        private readonly ILoggerContract _logger;

        public RedisKinnaRouteBus(IRedisService redis, ILoggerContract logger)
        {
            _redis = redis;
            _logger = logger;
        }

        public string InstanceId => ProcessInstanceId;

        public Task PublishToInstanceAsync(string instanceId, KinnaRouteCommand command, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
            ArgumentNullException.ThrowIfNull(command);
            cancellationToken.ThrowIfCancellationRequested();

            return _redis.PublishAsync(InstanceChannel(instanceId), command);
        }

        public Task PublishToAllAsync(KinnaRouteCommand command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            cancellationToken.ThrowIfCancellationRequested();

            return _redis.PublishAsync(BroadcastChannel, command);
        }

        public IDisposable Subscribe(Func<KinnaRouteCommand, Task> handler)
        {
            ArgumentNullException.ThrowIfNull(handler);

            var subscription = new Subscription(_redis, _logger, handler);
            var instanceChannel = InstanceChannel(ProcessInstanceId);

            // Redis 接收线程上只入队：这里绝不能阻塞，也不能抛异常回去（抛出去订阅会静默失效）
            _redis.Subscribe<KinnaRouteCommand>(instanceChannel, command =>
            {
                if (command != null)
                {
                    subscription.Post(command);
                }
            });

            _redis.Subscribe<KinnaRouteCommand>(BroadcastChannel, command =>
            {
                if (command != null)
                {
                    subscription.Post(command);
                }
            });

            return subscription;
        }

        private static string InstanceChannel(string instanceId) => ChannelPrefix + "inst:" + instanceId;

        /// <summary>
        /// 一次订阅。指令按到达顺序串行交给 handler，理由同踢人总线：
        /// 并发执行会让同一连接的多条推送乱序，还会在原生写队列上交错。
        /// </summary>
        private sealed class Subscription : IDisposable
        {
            private const int QueueCapacity = 2048;

            private readonly IRedisService _redis;
            private readonly ILoggerContract _logger;
            private readonly Channel<KinnaRouteCommand> _queue;
            private readonly Task _consumer;
            private int _disposed;

            internal Subscription(IRedisService redis, ILoggerContract logger, Func<KinnaRouteCommand, Task> handler)
            {
                _redis = redis;
                _logger = logger;

                _queue = Channel.CreateBounded<KinnaRouteCommand>(new BoundedChannelOptions(QueueCapacity)
                {
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = true,
                    SingleWriter = false,
                    AllowSynchronousContinuations = false
                });

                _consumer = ConsumeAsync(handler);
            }

            internal void Post(KinnaRouteCommand command)
            {
                if (_queue.Writer.TryWrite(command))
                {
                    return;
                }

                _logger.Warning(
                    $"[kinna] 跨副本推送指令队列已满，已丢弃: kind={command.TargetKind} " +
                    $"subject={command.SubjectId} user={command.UserId} group={command.GroupId}");
            }

            private async Task ConsumeAsync(Func<KinnaRouteCommand, Task> handler)
            {
                while (await _queue.Reader.WaitToReadAsync().ConfigureAwait(false))
                {
                    while (_queue.Reader.TryRead(out var command))
                    {
                        try
                        {
                            await handler(command).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            // 一条失败不能退出循环，否则之后所有推送都收不到
                            _logger.Error(
                                $"[kinna] 处理跨副本推送指令失败: kind={command.TargetKind} " +
                                $"subject={command.SubjectId} user={command.UserId} group={command.GroupId}", ex);
                        }
                    }
                }
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                try
                {
                    _redis.Unsubscribe(InstanceChannel(ProcessInstanceId));
                    _redis.Unsubscribe(BroadcastChannel);
                }
                catch (Exception ex)
                {
                    _logger.Warning($"[kinna] 退订跨副本推送频道失败: {ex.Message}");
                }

                _queue.Writer.TryComplete();

                if (!_consumer.IsCompleted)
                {
                    _logger.Debug("[kinna] 退订时仍有推送指令在途，剩余指令随停机丢弃");
                }
            }
        }
    }
}
