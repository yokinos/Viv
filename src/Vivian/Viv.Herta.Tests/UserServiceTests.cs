using Viv.Contracts.Abstractions.Models;
using Viv.Engine.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Fakes;
using Viv.Herta.Core.Entity.Dto.User;
using Viv.Herta.Core.Entity.Vo.User;
using Viv.Herta.Core.Service;

namespace Viv.Herta.Tests
{
    public class UserServiceTests
    {
        private const long RealmId = 1;
        private const long UserId = 2;

        private static (UserService Service, StubChatUserRepository Users) Create(long userId = UserId)
        {
            var users = new StubChatUserRepository();
            users.Users.Add(new EtChatUser
            {
                Id = UserId,
                RealmId = RealmId,
                LoginCode = "alice",
                NickName = "Alice",
                Avatar = "a.png",
                Signature = "hi"
            });
            users.Users.Add(new EtChatUser
            {
                Id = 5,
                RealmId = RealmId,
                NickName = "Bob",
                Avatar = "b.png"
            });
            users.Users.Add(new EtChatUser
            {
                Id = 9,
                RealmId = 500,
                NickName = "别的域"
            });

            var context = new TestContext
            {
                Snapshot = new VivContextContent { SubjectId = RealmId, UserId = userId }
            };

            return (new UserService(context, users), users);
        }

        [Fact]
        public async Task GetMe_返回自己的资料_不含口令()
        {
            var (service, _) = Create();

            var result = await service.GetMeAsync();

            Assert.True(result.Code >= 200);
            var typed = Assert.IsType<VivApiResult<ChatUserMeOutput>>(result);
            var me = typed.Data!;
            Assert.Equal("alice", me.LoginCode);
            Assert.Equal("Alice", me.NickName);
            Assert.Equal("hi", me.Signature);
        }

        [Fact]
        public async Task GetProfiles_只返回本域里查得到的人()
        {
            var (service, _) = Create();

            var result = await service.GetProfilesAsync(new GetProfilesRequest { UserIds = [5, 9, 0] });

            Assert.True(result.Code >= 200);
            var typed = Assert.IsType<VivApiResult<List<ChatUserProfileOutput>>>(result);
            var items = typed.Data!;
            var only = Assert.Single(items);
            Assert.Equal(5, only.UserId);
            Assert.Equal("Bob", only.NickName);
        }

        [Fact]
        public async Task GetProfiles_超过一百个_拒绝()
        {
            var (service, _) = Create();
            var ids = Enumerable.Range(1, 101).Select(x => (long)x).ToList();

            var result = await service.GetProfilesAsync(new GetProfilesRequest { UserIds = ids });

            Assert.False(result.Code >= 200);
            Assert.Contains("100", result.Message);
        }

        [Fact]
        public async Task UpdateProfile_改昵称_空昵称不落库()
        {
            var (service, users) = Create();

            var blank = await service.UpdateProfileAsync(new UpdateProfileRequest { NickName = "  " });

            Assert.False(blank.Code >= 200);
            Assert.Equal(0, users.UpdateCalls);
            Assert.Equal("Alice", users.Users[0].NickName);

            var updated = await service.UpdateProfileAsync(new UpdateProfileRequest
            {
                NickName = " 新名字 ",
                Signature = ""
            });

            Assert.True(updated.Code >= 200);
            Assert.Equal(1, users.UpdateCalls);
            Assert.Equal("新名字", users.Users[0].NickName);
            Assert.Equal("", users.Users[0].Signature);
        }

        [Fact]
        public async Task GetMe_没有登录身份_拒绝()
        {
            var users = new StubChatUserRepository();
            var service = new UserService(new TestContext(), users);

            var result = await service.GetMeAsync();

            Assert.False(result.Code >= 200);
            Assert.Contains("缺少登录身份", result.Message);
        }
    }
}
