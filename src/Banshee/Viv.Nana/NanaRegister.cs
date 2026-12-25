using Viv.Contracts;
using Viv.Delusion;
using Viv.Delusion.Extension;
using Viv.Delusion.Magic;
using Viv.Nana.Abstractions;
using Viv.Nana.Abstractions.Local;
using Viv.Nana.Local;

namespace Viv.Nana
{
    /// <summary>
    /// 核心注册期的扫描、本地队列命名与消费锁 Key。
    /// 传输无关的命名部件（事件基名 / 服务名 / 实例标识）在 <see cref="NanaNaming"/>；
    /// 具体 MQ 的地址拼法（队列 / 交换机 / topic / 订阅）在各自传输子模块。
    /// </summary>
    public static class NanaRegister
    {
        /// <summary>
        /// 扫描并返回消费者类型清单（供 Wolverine 显式 IncludeType + 传输适配器注册监听端点）
        /// </summary>
        public static List<Type> ScanConsumerTypes(List<FilterTypeOptions> consumerTypes)
        {
            if (consumerTypes.IsNullOrEmpty()) return [];

            return TypeScanMagic.ScanRange(consumerTypes);
        }

        /// <summary>
        /// 生成本地队列名称：{EventName}LocalQueue（去 Event 后缀）
        /// TestApexEvent → TestApexLocalQueue
        /// 进程内点对点队列（Wolverine LocalTransport），与跨进程 MQ 的 fanout 语义相对。
        /// </summary>
        public static string GetLocalQueueName(Type messageType) => $"{NanaNaming.GetEventBaseName(messageType)}LocalQueue";

        /// <summary>
        /// 注册期扫到的广播地址名（RabbitMQ：队列名；Pulsar：订阅名）。注册期 <c>VivLocator</c> 未初始化、拿不到 logger，先存下来由宿主启动后输出；
        /// 两个副本的地址相同就说明实例标识撞了。
        /// </summary>
        public static IReadOnlyList<string> BroadcastQueues { get; private set; } = [];

        /// <summary>记录广播地址名（只由 <c>AddVivWolverine</c> 的消费方注册段调用）</summary>
        public static void RecordBroadcastQueues(IReadOnlyList<string> broadcastQueues)
        {
            BroadcastQueues = broadcastQueues;
        }

        /// <summary>
        /// 注册期扫到的本地事件（<see cref="NanaLocalEvent"/> 子类）数量。
        /// 供 <c>NanaLocalEventPublisher</c> 首次构造时打一条启动日志 —— 注册期 VivLocator 尚未 Initialize，
        /// 拿不到 ILoggerContract，只能把结论存下来延后输出（与 Viv.Engine 的 LocalEventRegistration 同一手法）。
        /// </summary>
        public static int LocalEventTypeCount { get; private set; }

        /// <summary>
        /// 有事件类型、却扫不到消费者的本地事件（元素形如 "XxxEvent → XxxLocalQueue"）。
        /// 本地队列没有跨进程 MQ 那种「fanout 无绑定队列即丢弃」的兜底，无消费者就是消息进队列后无人处理，
        /// 启动时必须留痕，绝不静默吞。
        /// </summary>
        public static IReadOnlyList<string> OrphanLocalEvents { get; private set; } = [];

        /// <summary>
        /// 记录本地队列拓扑的扫描结果（只由 <c>AddVivWolverine</c> 的 3b) 段调用）
        /// </summary>
        public static void RecordLocalQueueScan(int eventTypeCount, IReadOnlyList<string> orphanLocalEvents)
        {
            LocalEventTypeCount = eventTypeCount;
            OrphanLocalEvents = orphanLocalEvents;
        }

        /// <summary>
        /// 框架消费锁 Key：<c>nana:{ServiceName}:{EventType}:{MessageId}</c>。
        /// 含服务名，避免 Apex / DeepRed 抢同一把锁导致只有一个服务进业务。
        /// </summary>
        public static string GetConsumerLockKey(string eventTypeName, long messageId)
        {
            return LockKeyMagic.Join(LockKeyMagic.NanaPrefix, NanaNaming.CurrentServiceName, eventTypeName, messageId);
        }

        /// <summary>
        /// 从 VivConsumer&lt;T&gt; 提取消息类型 T
        /// </summary>
        public static Type? ExtractMessageType(Type consumerType)
            => ExtractBaseChainGenericArgument(consumerType, typeof(VivConsumer<>));

        /// <summary>
        /// 从 VivLocalConsumer&lt;T&gt; 提取本地事件类型 T（与 <see cref="ExtractMessageType"/> 对称）。
        /// 返回 null 表示不是本地队列消费者。
        /// </summary>
        public static Type? ExtractLocalMessageType(Type consumerType)
            => ExtractBaseChainGenericArgument(consumerType, typeof(VivLocalConsumer<>));

        /// <summary>
        /// 沿基类链找 openGeneric（如 <c>VivConsumer&lt;&gt;</c>）并返回其闭合泛型实参
        /// </summary>
        private static Type? ExtractBaseChainGenericArgument(Type consumerType, Type openGeneric)
        {
            var baseType = consumerType.BaseType;
            while (baseType != null)
            {
                if (baseType.IsGenericType
                    && baseType.GetGenericTypeDefinition() == openGeneric)
                {
                    return baseType.GetGenericArguments()[0];
                }
                baseType = baseType.BaseType;
            }
            return null;
        }
    }
}
