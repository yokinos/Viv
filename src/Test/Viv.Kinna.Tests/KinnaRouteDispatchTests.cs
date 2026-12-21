using System.Text.Json;
using Viv.Fakes;
using Viv.Kinna.Connections;
using Viv.Kinna.Dispatch;
using Viv.Kinna.Options;
using Viv.Kinna.Ports;

namespace Viv.Kinna.Tests
{
    /// <summary>定向路由：目录命中本机走本地、命中他机只发凭证、目录为空按 Skipped、组目标广播。</summary>
    public class KinnaRouteDispatchTests
    {
        private const long SubjectId = 11;
        private const long UserId = 22;

        private sealed class TestHubPusher : IKinnaPusher<TestHub, string>
        {
            private readonly FakeKinnaPusher<string> _inner;

            public TestHubPusher(FakeKinnaPusher<string> inner) => _inner = inner;

            public KinnaPushPlan? Plan(string evt, KinnaPushContext? context) => _inner.Plan(evt, context);
        }

        private sealed class Setup
        {
            public RecordingKinnaClientSender Sender { get; } = new();
            public StubKinnaConnectionPool Pool { get; } = new();
            public RecordingKinnaRouteDirectory<TestHub> Directory { get; } = new();
            public RecordingKinnaRouteBus<TestHub> Bus { get; } = new();
            public RecordingLogger Logger { get; } = new();
            public StubKinnaSession<TestHub> Session { get; }
            public KinnaMessageDispatcher<TestHub, string> Dispatcher { get; }

            public Setup(FakeKinnaPusher<string> pusher)
            {
                Session = new StubKinnaSession<TestHub>(Pool, Sender, new Viv.Kinna.Contracts.KinnaKeys("kinna"), new KinnaOptions());
                Dispatcher = new KinnaMessageDispatcher<TestHub, string>(
                    Session,
                    new TestHubPusher(pusher),
                    Logger,
                    Directory,
                    Bus,
                    new KinnaPushExecutor<TestHub>(Session));
            }
        }

        private static KinnaPushPlan UserPlan(
            long subjectId = SubjectId,
            long userId = UserId,
            long authorId = 0,
            bool mirrorToSender = false,
            bool skipSenderClient = true)
            => new("user", "M", "payload", KinnaPushTarget.ToUser(subjectId, userId), authorId, mirrorToSender, skipSenderClient);

        [Fact]
        public async Task 单聊_用户在他机_只定向发到所属实例()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => UserPlan() };
            var setup = new Setup(pusher);
            setup.Directory.Owners["kinna:11:user:22"] = "other";

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Success, outcome);
            Assert.Empty(setup.Sender.Calls);
            var sent = Assert.Single(setup.Bus.SentToInstance);
            Assert.Equal("other", sent.InstanceId);
            Assert.Equal(KinnaTargetKind.User, sent.Command.TargetKind);
            Assert.Equal(UserId, sent.Command.UserId);
            Assert.Equal("M", sent.Command.Method);
            Assert.Equal("payload", JsonSerializer.Deserialize<string>(sent.Command.PayloadJson));
            Assert.Empty(setup.Bus.Broadcast);
        }

        [Fact]
        public async Task 单聊_用户在本机_直接本地发送不走通道()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => UserPlan() };
            var setup = new Setup(pusher);
            setup.Directory.Owners["kinna:11:user:22"] = setup.Bus.InstanceId;
            setup.Pool.ConnectionIds = ["c1", "c2"];

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Success, outcome);
            var call = Assert.Single(setup.Sender.Calls);
            Assert.Equal("Clients", call.TargetKind);
            Assert.Equal("c1,c2", call.TargetId);
            Assert.Empty(setup.Bus.SentToInstance);
            Assert.Empty(setup.Bus.Broadcast);
        }

        [Fact]
        public async Task 单聊_目录指本机但连接表为空_按Skipped处理()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => UserPlan() };
            var setup = new Setup(pusher);
            // 目录残留指向本机（连接刚被踢/注销，TTL 还没到），本机其实查不到人
            setup.Directory.Owners["kinna:11:user:22"] = setup.Bus.InstanceId;

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Skipped, outcome);
            Assert.Empty(setup.Sender.Calls);
            Assert.Empty(setup.Bus.SentToInstance);
            Assert.Empty(setup.Bus.Broadcast);
        }

        [Fact]
        public async Task 单聊_目录查不到_按Skipped处理且不广播()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => UserPlan() };
            var setup = new Setup(pusher);

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Skipped, outcome);
            Assert.Empty(setup.Sender.Calls);
            Assert.Empty(setup.Bus.SentToInstance);
            Assert.Empty(setup.Bus.Broadcast);
        }

        [Fact]
        public async Task 群聊_只广播一次_各实例本地投递()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => new KinnaPushPlan("group", "M", "payload", KinnaPushTarget.ToGroup(SubjectId, 5)) };
            var setup = new Setup(pusher);

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Success, outcome);
            Assert.Empty(setup.Sender.Calls);
            var command = Assert.Single(setup.Bus.Broadcast);
            Assert.Equal(KinnaTargetKind.Group, command.TargetKind);
            Assert.Equal(5, command.GroupId);
            Assert.Equal(0, command.UserId);
        }

        [Fact]
        public async Task 单聊_MirrorToSender_接收方与作者其它端分别按目录路由()
        {
            var pusher = new FakeKinnaPusher<string>
            {
                OnPlan = (_, _) => UserPlan(userId: 22, authorId: 33, mirrorToSender: true)
            };
            var setup = new Setup(pusher);
            setup.Directory.Owners["kinna:11:user:22"] = "other";
            setup.Directory.Owners["kinna:11:user:33"] = setup.Bus.InstanceId;
            setup.Pool.ConnectionsByUser[33] = ["author-other-app"];

            var outcome = await setup.Dispatcher.DispatchAsync("evt", new KinnaPushContext(3, SubjectId, 33, null));

            Assert.Equal(KinnaPushOutcome.Success, outcome);

            var routed = Assert.Single(setup.Bus.SentToInstance);
            Assert.Equal("other", routed.InstanceId);
            Assert.Equal(22, routed.Command.UserId);

            // 作者的其它端在本机：本地直发，但仍带发送方身份，供执行端按本机表剔除发起端
            var local = Assert.Single(setup.Sender.Calls);
            Assert.Equal("Clients", local.TargetKind);
            Assert.Equal(3, routed.Command.SenderAppId);
            Assert.Equal(33, routed.Command.SenderUserId);
        }

        [Fact]
        public async Task 发送失败_返回Failed不抛出()
        {
            var pusher = new FakeKinnaPusher<string> { OnPlan = (_, _) => UserPlan() };
            var setup = new Setup(pusher);
            setup.Directory.Owners["kinna:11:user:22"] = "other";
            setup.Bus.ThrowOnPublish = new InvalidOperationException("redis down");

            var outcome = await setup.Dispatcher.DispatchAsync("evt", null);

            Assert.Equal(KinnaPushOutcome.Failed, outcome);
            Assert.Single(setup.Logger.Errors);
        }
    }
}
