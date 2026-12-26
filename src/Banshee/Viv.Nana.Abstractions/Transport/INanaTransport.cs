using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Viv.Nana.Abstractions.Options;
using Wolverine;

namespace Viv.Nana.Abstractions.Transport
{
    /// <summary>
    /// MQ 传输适配器 —— 把 Viv.Nana 的拓扑语义（事件目的地 / 每服务订阅 / PerInstance 广播 /
    /// 预取与并发 / 连接与健康检查）翻译成具体 MQ 的 Wolverine 端点配置。
    ///
    /// 编排层（AddVivWolverine）只依赖本接口，不出现任何具体 MQ 的 API；
    /// 新增第三种 MQ = 新增一个实现 + 在 <see cref="NanaTransportCatalog"/> 注册。
    /// </summary>
    public interface INanaTransport
    {
        MqProvider Provider { get; }

        /// <summary>
        /// 健康检查注册名（RabbitMQ 保持 "rabbitmq"，兼容现有探针/看板）
        /// </summary>
        string HealthCheckName { get; }

        /// <summary>
        /// 传输专属 DI（Pulsar 路由器 / 命名空间校验 / 信封发送器）
        /// </summary>
        void RegisterServices(IServiceCollection services, NanaOptions options);

        /// <summary>
        /// 连接配置（UseRabbitMq / UsePulsar + 自动预配）
        /// </summary>
        void Configure(WolverineOptions opts, NanaOptions options);

        /// <summary>
        /// 为一个跨进程消费者声明监听端点（交换/队列/订阅/队列参数全部在这里落地）。
        /// 返回该消费者在本传输上的订阅地址（RabbitMQ：队列名；Pulsar：订阅名），
        /// 供 PerInstance 广播撞名诊断输出。
        /// </summary>
        string Listen(WolverineOptions opts, NanaOptions options, Type consumerType, Type eventType, NanaConsumerAttribute? attr);

        /// <summary>
        /// 为一个跨进程事件声明发布端点/路由
        /// </summary>
        void Publish(WolverineOptions opts, NanaOptions options, Type eventType);

        IHealthCheck CreateHealthCheck(NanaOptions options);
    }
}
