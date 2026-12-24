using Viv.Contracts.Abstractions.Models;
using Viv.Entity.Database.Herta;
using Viv.Fakes;
using Viv.Herta.Core.Entity.Dto.Friend;
using Viv.Herta.Core.Entity.Vo.Friend;
using Viv.Herta.Core.Service;
using Viv.Engine.Abstractions;

namespace Viv.Herta.Tests
{
    public class FriendServiceTests
    {
        private const long RealmId = 1;
        private const long Me = 2;
        private const long Other = 5;

        private static (FriendService Service, StubChatUserRepository Users, StubChatRelationRepository Relations, StubChatFriendApplyRepository Applies, StubChatBlackRepository Blacks) Create()
        {
            var users = new StubChatUserRepository();
            users.Users.Add(new EtChatUser { Id = Me, RealmId = RealmId, NickName = "我" });
            users.Users.Add(new EtChatUser { Id = Other, RealmId = RealmId, NickName = "对方", Avatar = "b.png" });

            var relations = new StubChatRelationRepository();
            var applies = new StubChatFriendApplyRepository();
            var blacks = new StubChatBlackRepository();
            var context = new TestContext
            {
                Snapshot = new VivContextContent { SubjectId = RealmId, UserId = Me }
            };

            var service = new FriendService(context, users, relations, applies, blacks);
            return (service, users, relations, applies, blacks);
        }

        [Fact]
        public async Task Apply_写入待处理申请_重复申请不追加()
        {
            var (service, _, _, applies, _) = Create();

            Assert.True((await service.ApplyAsync(new FriendApplyRequest { UserId = Other, Remark = " hi " })).Code >= 200);
            Assert.True((await service.ApplyAsync(new FriendApplyRequest { UserId = Other })).Code >= 200);

            var row = Assert.Single(applies.Rows);
            Assert.Equal(Me, row.ApplyChatUserId);
            Assert.Equal(Other, row.TargetChatUserId);
            Assert.Equal("hi", row.Remark);
            Assert.Equal(0, row.Status);
        }

        [Fact]
        public async Task Handle_同意后两边都是好友()
        {
            var (service, _, relations, applies, _) = Create();
            await service.ApplyAsync(new FriendApplyRequest { UserId = Other });

            var incoming = new TestContext { Snapshot = new VivContextContent { SubjectId = RealmId, UserId = Other } };
            var theirService = new FriendService(incoming, new StubChatUserRepository
            {
                Users = { new EtChatUser { Id = Me, RealmId = RealmId, NickName = "我" }, new EtChatUser { Id = Other, RealmId = RealmId } }
            }, relations, applies, new StubChatBlackRepository());

            var result = await theirService.HandleApplyAsync(new HandleFriendApplyRequest { ApplyId = applies.Rows[0].Id, Accept = true });

            Assert.True(result.Code >= 200);
            Assert.Equal(1, applies.Rows[0].Status);
            Assert.Equal(2, relations.Rows.Count);
            Assert.Contains(relations.Rows, x => x.SelfChatUserId == Me && x.TargetChatUserId == Other && x.RelationStatus == 1);
            Assert.Contains(relations.Rows, x => x.SelfChatUserId == Other && x.TargetChatUserId == Me && x.RelationStatus == 1);
        }

        [Fact]
        public async Task AddBlack_好友从列表消失_单聊方向能查到拉黑()
        {
            var (service, _, relations, _, blacks) = Create();
            relations.Rows.Add(new EtChatUserRelation
            {
                RealmId = RealmId,
                SelfChatUserId = Me,
                TargetChatUserId = Other,
                RelationStatus = 1
            });

            Assert.True((await service.AddBlackAsync(new FriendUserRequest { UserId = Other })).Code >= 200);

            Assert.NotNull(blacks.Rows[0]);
            Assert.NotNull(relations.Rows[0].BlackAt);

            var listed = Assert.IsType<VivApiResult<List<FriendItemOutput>>>(await service.ListFriendsAsync());
            Assert.Empty(listed.Data!);

            Assert.True(await blacks.IsBlockedAsync(RealmId, Other, Me));
        }

        [Fact]
        public async Task Apply_被拉黑_拒绝且不写申请()
        {
            var (service, _, _, applies, blacks) = Create();
            blacks.Rows.Add(new EtChatBlack { RealmId = RealmId, SelfChatUserId = Other, TargetChatUserId = Me });

            var result = await service.ApplyAsync(new FriendApplyRequest { UserId = Other });

            Assert.False(result.Code >= 200);
            Assert.Empty(applies.Rows);
        }
    }
}
