using Viv.Contracts.Abstractions.Models;
using Viv.Fakes;
using Viv.Kinna.Connections;
using Viv.Kinna.Contracts;
using Viv.Kinna.Options;

namespace Viv.Kinna.Tests
{
    /// <summary>连接生命周期对路由目录的维护：登记写、心跳续、最后一个连接离开才释放。</summary>
    public class KinnaRouteDirectoryCoordinatorTests
    {
        private const long SubjectId = 1;
        private const long UserId = 2;

        private static VivContextContent Identity(long appId) => new() { AppId = appId, SubjectId = SubjectId, UserId = UserId };

        private static (KinnaConnectionCoordinator<TestHub> Coordinator, RecordingKinnaRouteDirectory<TestHub> Directory,
            RecordingKinnaRouteBus<TestHub> Bus, KinnaConnectionPool Pool) Create()
        {
            var pool = new KinnaConnectionPool();
            var session = new StubKinnaSession<TestHub>(
                pool,
                new RecordingKinnaClientSender(),
                new KinnaKeys("kinna"),
                new KinnaOptions { EntryTtlSeconds = 90, SingleConnectionPerApp = true });
            var directory = new RecordingKinnaRouteDirectory<TestHub>();
            var bus = new RecordingKinnaRouteBus<TestHub> { InstanceId = "inst-a" };
            var coordinator = new KinnaConnectionCoordinator<TestHub>(
                session,
                new RecordingLogger(),
                routeDirectory: directory,
                routeBus: bus);
            return (coordinator, directory, bus, pool);
        }

        [Fact]
        public async Task 登记_写入本用户所属实例且TTL大于租约()
        {
            var (coordinator, directory, bus, _) = Create();

            await coordinator.RegisterAsync("c1", Identity(10));

            Assert.Equal("inst-a", directory.Owners["kinna:1:user:2"]);
            var set = Assert.Single(directory.Sets);
            Assert.Equal(bus.InstanceId, set.InstanceId);
            Assert.Equal(TimeSpan.FromSeconds(180), set.Ttl);
        }

        [Fact]
        public async Task 心跳_续期路由目录()
        {
            var (coordinator, directory, _, _) = Create();
            await coordinator.RegisterAsync("c1", Identity(10));
            var before = directory.Renews.Count;

            await coordinator.PingAsync("c1");

            Assert.True(directory.Renews.Count > before);
            Assert.Contains(directory.Renews, r => r.Key == "kinna:1:user:2" && r.Renewed);
            Assert.Equal("inst-a", directory.Owners["kinna:1:user:2"]);
        }

        [Fact]
        public async Task 心跳_目录已被其它实例接管时不抢回owner()
        {
            var (coordinator, directory, _, _) = Create();
            await coordinator.RegisterAsync("c1", Identity(10));

            // 用户在另一台实例重新登录并接管了目录，本机旧连接还没被踢掉
            directory.Owners["kinna:1:user:2"] = "inst-b";

            await coordinator.PingAsync("c1");

            Assert.Equal("inst-b", directory.Owners["kinna:1:user:2"]);
            Assert.Contains(directory.Renews, r => r.Key == "kinna:1:user:2" && !r.Renewed);
            // 心跳不能走覆盖写（SetOwner）：登记之后 Sets 不应再增加
            Assert.Single(directory.Sets);
        }

        [Fact]
        public async Task 心跳_目录条目丢失时重建()
        {
            var (coordinator, directory, _, _) = Create();
            await coordinator.RegisterAsync("c1", Identity(10));

            directory.Owners.Remove("kinna:1:user:2");

            await coordinator.PingAsync("c1");

            Assert.Equal("inst-a", directory.Owners["kinna:1:user:2"]);
        }

        [Fact]
        public async Task 注销_同用户还有其它App连接时不释放_最后一个离开才删()
        {
            var (coordinator, directory, _, _) = Create();
            await coordinator.RegisterAsync("c1", Identity(10));
            await coordinator.RegisterAsync("c2", Identity(20));

            await coordinator.UnregisterAsync("c1");
            Assert.Equal("inst-a", directory.Owners["kinna:1:user:2"]);
            Assert.Empty(directory.Removes);

            await coordinator.UnregisterAsync("c2");
            Assert.False(directory.Owners.ContainsKey("kinna:1:user:2"));
            var removed = Assert.Single(directory.Removes);
            Assert.Equal("inst-a", removed.InstanceId);
        }

        [Fact]
        public async Task 目录写入失败_不阻断连接登记()
        {
            var (coordinator, directory, _, _) = Create();
            directory.ThrowOnSet = new InvalidOperationException("redis down");

            var connected = await coordinator.RegisterAsync("c1", Identity(10));

            Assert.NotNull(connected);
            Assert.Empty(directory.Owners); // 目录没写成，但连接登记本身成功
            Assert.Single(directory.Sets);  // 确实尝试写过一次
        }
    }
}
