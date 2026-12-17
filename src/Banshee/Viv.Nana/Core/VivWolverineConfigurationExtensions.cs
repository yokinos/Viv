using JasperFx.CodeGeneration.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Reflection;
using Viv.Contracts.Interface;
using Viv.Delusion.Magic;
using Viv.Log;
using Viv.Nana.Local;
using Viv.Nana.Options;
using Viv.Nana.Transport;
using Viv.Nana.Transport.Pulsar;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Persistence;

namespace Viv.Nana.Core
{
    /// <summary>
    /// Wolverine 消息总线配置扩展 — 在 <c>AddViv()</c> 中通过 <c>services.AddVivWolverine(...)</c> 调用。
    ///
    /// 本类是「编排层」：扫描消费者与事件、本地队列拓扑、全局失败策略、EF Saga 持久化。
    /// 具体 MQ 的连接配置、端点拓扑、队列/订阅参数全部由 <see cref="INanaTransport"/> 适配器负责
    /// （RabbitMQ / Pulsar 各一份实现），这里不出现任何单一 MQ 的 API。
    /// </summary>
    public static class VivWolverineConfigurationExtensions
    {
        /// <summary>
        /// 服务定位白名单的默认项。
        ///
        /// 这几个契约的实现是 internal，生成的 handler 代码在另一个程序集里编译，
        /// 写不出 <c>new LocalEventBus(...)</c> 这类构造，只能从作用域容器取，所以逐条列在这里。
        /// 本程序集之外的同类实现（如 <c>Viv.Outbox</c> 的 <c>IVivOutbox</c>）由调用方经
        /// <c>extraServiceLocationTypes</c> 传入 —— <c>Viv.Outbox → Viv.Nana</c> 是单向引用，这里写不出来。
        /// </summary>
        private static readonly Type[] DefaultServiceLocationTypes =
        [
            typeof(IVivLocalEventBus),
            typeof(IVivUnitOfWork),
            typeof(IVivInbox)
        ];

        public static IServiceCollection AddVivWolverine(this IServiceCollection services, NanaOptions nanaOptions, List<Type>? sagaTypes, IReadOnlyList<Type>? extraServiceLocationTypes = null)
        {
            // 实例标识要在 opts 配置闭包读它之前定下来：广播地址名（{EventName}Queue/Subscription.{Service}.{InstanceId}）
            // 在这个闭包里生成，晚一步就会用上默认推导值。
            NanaRegister.SetInstanceId(nanaOptions.InstanceId);

            // 传输适配器与 Pulsar 租户路由在注册期定下来：路由的 AllTargets 决定订阅/发送端点拓扑，
            // 而 Wolverine 的端点 API 收的是启动期写死的 topic 字符串，不能在运行期才枚举。
            var transport = NanaTransportFactory.Create(nanaOptions);
            IPulsarTenantRouter? pulsarRouter = null;
            if (transport.Provider == MqProvider.Pulsar)
            {
                PulsarTopology.ValidateOptions(nanaOptions.Pulsar);
                pulsarRouter = PulsarTenantRouterFactory.Create(nanaOptions);
                PulsarTopology.ValidateTargets(pulsarRouter.AllTargets, nameof(IPulsarTenantRouter));
                // 发布器（Scoped）注入同一实例，按信封上下文解析目标命名空间
                services.AddSingleton(pulsarRouter);

                // 启动期命名空间校验：注册在 AddWolverine 之前 → 先于 Wolverine 监听器启动；
                // 缺失命名空间时抛异常中止宿主启动，避免运行期循环刷 Namespace not found。
                // AdminUrl 未配时校验器自身跳过并记 Warning（不阻塞没配管理地址的宿主）。
                var routerForValidation = pulsarRouter;
                services.AddSingleton<IHostedService>(sp => new PulsarNamespaceStartupValidator(
                    nanaOptions,
                    routerForValidation,
                    sp.GetService<ILoggerContract>()));
            }

            services.AddWolverine(opts =>
            {
                // 0) 服务定位白名单。Wolverine 默认 ServiceLocationPolicy.NotAllowed：
                //    生成代码构造不出来的依赖直接报错，不再退回服务定位。
                //    上面那三个契约的实现是 internal，只能从作用域容器取，所以逐条点名放行。
                //    名单必须齐：漏一个，该 handler 的消息会全部进死信，异常里会写出缺哪个类型，照着补一行即可。
                //    其余项目里的同类实现由 extraServiceLocationTypes 传进来。
                opts.ServiceLocationPolicy = ServiceLocationPolicy.NotAllowed;
                foreach (var serviceType in DefaultServiceLocationTypes)
                    opts.CodeGeneration.AlwaysUseServiceLocationFor(serviceType);
                if (extraServiceLocationTypes is not null)
                    foreach (var serviceType in extraServiceLocationTypes)
                        opts.CodeGeneration.AlwaysUseServiceLocationFor(serviceType);

                // 1) 传输连接：RabbitMQ → UseRabbitMq(uri).AutoProvision()；Pulsar → UsePulsar(ServiceUrl)
                transport.Configure(opts, nanaOptions);

                // 2) 消费方：具体拓扑（exchange/queue 或 topic/subscription）由传输适配器落地。
                //    默认每服务一条订阅（Shared 拓扑），多实例共享、竞争消费，同服务只执行一次由消费锁保证；
                //    Topology = PerInstance 时每实例一条，消息复制 N 份；此时不能有消费锁。
                // 本地队列消费者（VivLocalConsumer<T>）：事件类型 → 消费者类型。
                // 供 3b) 查 [NanaConsumer] 与判定孤儿事件用，不在这里注册 MQ 拓扑。
                var localConsumers = new Dictionary<Type, Type>();

                // 注册期拿不到 logger，广播地址名先存下来（与 RecordLocalQueueScan 同一手法）
                var broadcastAddresses = new List<string>();

                foreach (var consumerType in NanaRegister.ScanConsumerTypes(nanaOptions.ConsumerTypes))
                {
                    opts.Discovery.IncludeType(consumerType);

                    var attr = consumerType.GetCustomAttribute<NanaConsumerAttribute>();
                    var perInstance = attr?.Topology == ConsumerTopology.PerInstance;

                    var messageType = NanaRegister.ExtractMessageType(consumerType);
                    if (messageType == null)
                    {
                        // PerInstance 是跨进程 MQ 的订阅拓扑，标在本地队列消费者上不会生效，注册期直接抛
                        if (perInstance)
                            throw new InvalidOperationException(
                                $"{consumerType.Name} 的 [NanaConsumer] 指定了 Topology = PerInstance，" +
                                "但它不是 VivConsumer<T> 子类（本地队列消费者）。PerInstance 只适用于跨进程 MQ 消费者。");

                        // 不是跨进程 MQ 消费者。若是 VivLocalConsumer<T>，登记给 3b)。
                        // 注意 Discovery.IncludeType 在上面已经调过，Wolverine 照样能发现它的 HandleAsync ——
                        // 本地消费者的发现路径与跨进程消费者完全一致，只有队列拓扑不同。
                        var localEventType = NanaRegister.ExtractLocalMessageType(consumerType);
                        if (localEventType != null) localConsumers[localEventType] = consumerType;
                        continue;
                    }

                    // 广播消费者必须单监听 + 单并行，否则单连接/单订阅上的消息会乱序
                    if (perInstance && (attr!.ConsumerCount > 0 || attr.MaximumParallelMessages > 0))
                        throw new InvalidOperationException(
                            $"{consumerType.Name} 的 [NanaConsumer] 同时指定了 Topology = PerInstance 与 " +
                            "ConsumerCount / MaximumParallelMessages。PerInstance 固定单监听 + 单并行，不能覆盖。");

                    // Pulsar 没有多监听器概念（Shared 订阅由多实例分摊、单实例并发用 MaximumParallelMessages 控制）：
                    // 配了 ConsumerCount 不会生效，启动期直接说死，不静默忽略
                    if (transport.Provider == MqProvider.Pulsar && attr?.ConsumerCount > 0)
                        throw new InvalidOperationException(
                            $"{consumerType.Name} 的 [NanaConsumer] 指定了 ConsumerCount，但 Pulsar 传输没有多监听器概念：" +
                            "并发由多实例共享订阅 + MaximumParallelMessages 控制，请去掉 ConsumerCount 或改用 RabbitMQ。");

                    var address = transport.Listen(opts, nanaOptions, consumerType, messageType, attr);
                    if (perInstance)
                        broadcastAddresses.Add(address);
                }

                NanaRegister.RecordBroadcastQueues(broadcastAddresses);

                // 3) 发布路由：所有 NanaEvent → 传输目的地（RabbitMQ：fanout exchange；
                //    Pulsar：每个路由目标命名空间各一个 topic 发送端点）
                foreach (var eventType in TypeScanMagic.ScanTypes<NanaEvent>())
                {
                    transport.Publish(opts, nanaOptions, eventType);
                }

                // 3b) 本地队列拓扑：所有 NanaLocalEvent → 进程内本地队列（与 3) 的出网语义相对）
                //     与 3) 对称：同样按事件类型逐条声明端点 + 注册路由，只是端点换成 local（Wolverine LocalTransport）。
                //     NanaLocalEvent 不是 NanaEvent 子类，3) 的 ScanTypes<NanaEvent>() 扫不到它，两条线互不干扰；
                //     反过来说——它一旦继承 NanaEvent，这里和 3) 都会注册，发布即双发。由 NanaLocalEventTests 守住。
                //     已实测：PascalCase 队列名在 LocalQueue(name) 与 ToLocalQueue(name) 之间能对上，端到端投递正常。
                var localEventTypes = TypeScanMagic.ScanTypes<NanaLocalEvent>();
                var orphanLocalEvents = new List<string>();

                foreach (var eventType in localEventTypes)
                {
                    var queueName = NanaRegister.GetLocalQueueName(eventType);
                    var envelopeType = typeof(NanaLocalEnvelope<>).MakeGenericType(eventType);

                    var localQueue = opts.LocalQueue(queueName);
                    opts.PublishMessage(envelopeType).ToLocalQueue(queueName);

                    // 本地消费者同样吃 [NanaConsumer]，但只有 MaximumParallelMessages 有意义 ——
                    // PrefetchCount / ConsumerCount 是网络 MQ 概念，本地队列既没有预取也没有多监听器。
                    if (localConsumers.TryGetValue(eventType, out var localConsumerType))
                    {
                        var localAttr = localConsumerType.GetCustomAttribute<NanaConsumerAttribute>();
                        if (localAttr?.MaximumParallelMessages > 0)
                            localQueue.MaximumParallelMessages(localAttr.MaximumParallelMessages);
                    }
                    else
                    {
                        // 无消费者：消息进队列后无人处理（本地队列没有跨进程 MQ 无订阅即丢弃的兜底）
                        orphanLocalEvents.Add($"{eventType.Name} → {queueName}");
                    }
                }

                NanaRegister.RecordLocalQueueScan(localEventTypes.Count, orphanLocalEvents);

                // 4) 全局失败策略：使用指数退避重试（基础延迟5s，最大60s，带抖动），重试次数由配置 RetryCount 决定
                //    重试全部失败后移入死信队列（DLQ）
                //    VivRequeueException（消费者要求重投）也走同一重试路径
                //    Pulsar 注意：未配置原生 DLQ 主题 / 消息存储时 MoveToErrorQueue 会记录日志后丢弃消息；
                //    接原生 Retry/DLQ 又会接管全局策略，行为需实测后再决定（见 PulsarTransportAdapter 注释）
                var retryTimes = GenerateExponentialBackoff(Math.Max(1, nanaOptions.RetryCount), 5 * 1000, 60 * 1000);
                opts.Policies.OnException<Exception>()
                    .RetryWithCooldown(retryTimes)
                    .Then
                    .MoveToErrorQueue();

                // 5) EF Saga 持久化（SagaConnectionString 已配且扫到 saga 类型才启用）
                if (sagaTypes is { Count: > 0 })
                {
                    // Lightweight = 无 durable outbox：saga 状态变更直接走 DbContext 事务，
                    // 不要求数据库消息持久化（Eager 默认会要求，导致 "not using Database backed message persistence"）。
                    opts.UseEntityFrameworkCoreTransactions(TransactionMiddlewareMode.Lightweight);
                    foreach (var sagaType in sagaTypes)
                        opts.Discovery.IncludeType(sagaType);
                }
            });

            return services;
        }

        /// <summary>
        /// 生成指数退避时间集合（带随机抖动）
        /// </summary>
        /// <param name="retryCount">重试次数</param>
        /// <param name="baseDelay">基础延迟（毫秒），默认 200</param>
        /// <param name="maxDelay">最大延迟（毫秒），默认 5000</param>
        /// <returns>指数退避时间集合</returns>
        private static TimeSpan[] GenerateExponentialBackoff(int retryCount, int baseDelay = 200, int maxDelay = 5000)
        {
            if (retryCount <= 0)
                return [];

            var result = new TimeSpan[retryCount];

            for (int i = 0; i < retryCount; i++)
            {
                // 指数增长：baseDelay * 2^i
                var delay = baseDelay * (int)Math.Pow(2, i);
                delay = Math.Min(delay, maxDelay);
                // 随机抖动 0-30%，防止惊群
                var jitter = RandomMagic.Next(0, (int)(delay * 0.3));
                result[i] = TimeSpan.FromMilliseconds(delay + jitter);
            }

            return result;
        }
    }
}
