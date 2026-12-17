using Microsoft.Extensions.Diagnostics.HealthChecks;
using Viv.Nana.Options;

namespace Viv.Nana.Transport
{
    /// <summary>
    /// 按 <see cref="NanaOptions.Provider"/> 给出健康检查注册名与实现。
    /// Engine 只调这一处：MQ 客户端包（RabbitMQ.Client / DotPulsar）留在 Viv.Nana，Engine 不直接引用；
    /// 名称与实现都由传输适配器给出，新增传输只需在 <see cref="NanaTransportFactory"/> 注册，不必改这里。
    /// </summary>
    public static class NanaHealthChecks
    {
        public static (string Name, IHealthCheck Check) Create(NanaOptions options)
        {
            var transport = NanaTransportFactory.Create(options);
            return (transport.HealthCheckName, transport.CreateHealthCheck(options));
        }
    }
}
