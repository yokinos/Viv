using Viv.Nana.Abstractions.Options;
using Viv.Nana.Pulsar;
using Viv.Nana.RabbitMq;
using Viv.Nana.Transport;

namespace Viv.Nana.Tests
{
    /// <summary>健康检查分派：检查名与实现都跟着 Provider 走（RabbitMQ 名称保持历史值 "rabbitmq"）</summary>
    public class NanaHealthChecksTests
    {
        [Fact]
        public void 默认RabbitMQ_健康检查名与实现对得上()
        {
            var options = new NanaOptions();

            var (name, check) = NanaHealthChecks.Create(options);

            Assert.Equal("rabbitmq", name);
            Assert.IsType<RabbitMqHealthCheck>(check);
        }

        [Fact]
        public void Pulsar_健康检查名与实现对得上()
        {
            var options = new NanaOptions { Provider = MqProvider.Pulsar };

            var (name, check) = NanaHealthChecks.Create(options);

            Assert.Equal("pulsar", name);
            Assert.IsType<PulsarHealthCheck>(check);
        }
    }
}
