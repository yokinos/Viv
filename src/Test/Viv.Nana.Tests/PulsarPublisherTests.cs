using System.Reflection;
using Viv.Contracts.Abstractions.Models;
using Viv.Fakes;
using Viv.Nana.Core;
using Wolverine;
using Viv.Contracts.Abstractions.Enums;
using Viv.Contracts.Exceptions;
using Viv.Nana.Pulsar;
using Viv.Nana.Abstractions.Options;
using Viv.Nana.Abstractions;

namespace Viv.Nana.Tests
{
    /// <summary>
    /// Pulsar 分支的发布路由：按 IPulsarTenantRouter 解析目标命名空间后用 EndpointFor(topicPath) 指定端点，
    /// 不能走无目标的 PublishAsync（会把同一条事件扇出到所有已注册目标）；延迟重投用 DeliveryOptions.ScheduleDelay。
    /// </summary>
    public class PulsarPublisherTests
    {
        /// <summary>捕获发给某个 IDestinationEndpoint 的信封与 DeliveryOptions（TestProxy 只记第一个实参，不够用）</summary>
        public class CapturingEndpoint : DispatchProxy
        {
            public object? Message { get; private set; }

            public DeliveryOptions? Options { get; private set; }

            public List<string> Calls { get; } = [];

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                Calls.Add(targetMethod?.Name ?? "?");
                if (args is { Length: > 0 }) Message = args[0];
                if (args is { Length: > 1 }) Options = args[1] as DeliveryOptions;

                var returnType = targetMethod?.ReturnType;
                if (returnType == typeof(ValueTask)) return ValueTask.CompletedTask;
                if (returnType == typeof(Task)) return Task.CompletedTask;
                if (returnType is not null && returnType.IsValueType)
                    return Activator.CreateInstance(returnType);
                return null;
            }
        }

        private static NanaOptions PulsarOptions(Action<PulsarOptions>? configure = null)
        {
            var options = new NanaOptions { Provider = MqProvider.Pulsar };
            configure?.Invoke(options.Pulsar);
            return options;
        }

        private static (NanaEventPublisher Publisher, IMessageBus Bus, TestProxy BusProxy, CapturingEndpoint Endpoint, TestContext Context)
            Create(NanaOptions? options = null, long appId = 0, long subjectId = 0)
        {
            options ??= PulsarOptions();
            var endpointProxy = DispatchProxy.Create<IDestinationEndpoint, CapturingEndpoint>();
            var endpoint = (CapturingEndpoint)(object)endpointProxy;
            TestProxy busProxy = null!;
            var bus = TestProxy.Create<IMessageBus>(p =>
            {
                busProxy = p;
                p.Returns[typeof(IDestinationEndpoint)] = endpointProxy;
            });

            var context = new TestContext
            {
                Snapshot = new VivContextContent { AppId = appId, SubjectId = subjectId }
            };

            var publisher = new NanaEventPublisher(
                context,
                bus,
                new RecordingLogger(),
                Microsoft.Extensions.Options.Options.Create(options),
                new PulsarEnvelopeSender(new DefaultPulsarTenantRouter(options)));

            return (publisher, bus, busProxy, endpoint, context);
        }

        [Fact]
        public async Task Pulsar发布_按默认路由发到topic端点()
        {
            var (publisher, _, busProxy, endpoint, _) = Create();

            Assert.True(await publisher.PublishAsync(new TestApexEvent { Payload = "x" }));

            Assert.Contains(nameof(IMessageBus.EndpointFor), busProxy.Calls);
            Assert.Equal("pulsar://persistent/public/default/TestApexTopic", busProxy.LastArg);
            Assert.Contains(nameof(IDestinationEndpoint.SendAsync), endpoint.Calls);
            Assert.IsType<NanaEnvelope<TestApexEvent>>(endpoint.Message);
            Assert.Null(endpoint.Options);
        }

        [Fact]
        public async Task Pulsar发布_命中路由规则发到对应命名空间()
        {
            var options = PulsarOptions(p => p.Routes.Add(new PulsarRouteOptions
            {
                SubjectId = 2,
                Tenant = "vip",
                Namespace = "ns-2"
            }));
            var (publisher, _, busProxy, _, _) = Create(options, appId: 1, subjectId: 2);

            await publisher.PublishAsync(new TestApexEvent());

            Assert.Equal("pulsar://persistent/vip/ns-2/TestApexTopic", busProxy.LastArg);
        }

        [Fact]
        public async Task Pulsar延迟发布_用DeliveryOptions带ScheduleDelay()
        {
            var (publisher, _, _, endpoint, _) = Create();

            Assert.True(await publisher.PublishDelayAsync(TimeSpan.FromSeconds(5), new TestApexEvent()));

            Assert.Equal(TimeSpan.FromSeconds(5), endpoint.Options?.ScheduleDelay);
            var envelope = Assert.IsType<NanaEnvelope<TestApexEvent>>(endpoint.Message);
            Assert.Equal(5d, envelope.DelaySecond);
        }

        [Fact]
        public async Task Pulsar原样重发_按信封上下文路由而不按当前上下文()
        {
            // 发件箱重试发生在后台作用域：当前上下文是空的，信封里冻结的 SubjectId 才是路由依据
            var options = PulsarOptions(p => p.Routes.Add(new PulsarRouteOptions
            {
                SubjectId = 2,
                Tenant = "vip",
                Namespace = "ns-2"
            }));
            var (publisher, _, busProxy, _, _) = Create(options, appId: 0, subjectId: 0);

            var envelope = new NanaEnvelope<TestApexEvent>
            {
                Content = new TestApexEvent(),
                Context = new VivContextContent { AppId = 1, SubjectId = 2 }
            };

            Assert.True(await publisher.PublishEnvelopeAsync(envelope));

            Assert.Equal("pulsar://persistent/vip/ns-2/TestApexTopic", busProxy.LastArg);
        }

        [Fact]
        public async Task Pulsar信封延迟重投_保留原信封并带ScheduleDelay()
        {
            var (publisher, _, busProxy, endpoint, _) = Create();

            var envelope = new NanaEnvelope<TestApexEvent>
            {
                Content = new TestApexEvent(),
                Context = new VivContextContent { AppId = 1, SubjectId = 2 },
                ReDeliverCount = 1
            };

            Assert.True(await publisher.PublishDelayAsync(TimeSpan.FromSeconds(30), envelope));

            Assert.Equal("pulsar://persistent/public/default/TestApexTopic", busProxy.LastArg);
            Assert.Equal(TimeSpan.FromSeconds(30), endpoint.Options?.ScheduleDelay);
            Assert.Same(envelope, endpoint.Message);
        }

        [Fact]
        public async Task Pulsar发布失败_抛Pulsar连接异常()
        {
            var bus = TestProxy.Create<IMessageBus>(p =>
            {
                p.ThrowOnAnyCall = true;
                p.ThrowException = new InvalidOperationException("broker down");
            });
            var options = PulsarOptions();
            var publisher = new NanaEventPublisher(
                new TestContext(),
                bus,
                new RecordingLogger(),
                Microsoft.Extensions.Options.Options.Create(options),
                new PulsarEnvelopeSender(new DefaultPulsarTenantRouter(options)));

            var ex = await Assert.ThrowsAsync<VivConnectionException>(
                async () => await publisher.PublishAsync(new TestApexEvent()));

            Assert.Equal(VivConnType.Pulsar, ex.ConnType);
        }
    }
}
