using Viv.Contracts.Abstractions.Models;
using Viv.Entity.Database.Herta;
using Viv.EventContracts.Herta;
using Viv.Fakes;
using Viv.Herta.Core.Entity.Dto.Chat;
using Viv.Herta.Core.Service;

namespace Viv.Herta.Tests
{
    public class GroupEntryServiceTests
    {
        private const long RealmId = 1;
        private const long Me = 2;
        private const long GroupId = 40;

        private static (GroupEntryService Service, RecordingOutbox Outbox, StubChatGroupRepository Groups, StubChatGroupMemberRepository Members, StubGroupNoticeRepository Notices, StubGroupJoinApplyRepository Joins) Create(int role = 2)
        {
            var outbox = new RecordingOutbox();
            var groups = new StubChatGroupRepository
            {
                Group = new EtGroupChat { Id = GroupId, RealmId = RealmId, Name = "设计组", MaxMemberCount = 200, JoinVerifyType = 1 }
            };
            var members = new StubChatGroupMemberRepository
            {
                IsMember = false,
                Operator = new EtGroupChatMember { UserId = Me, MemberRole = role }
            };
            var users = new StubChatUserRepository();
            users.Users.Add(new EtChatUser { Id = Me, RealmId = RealmId, NickName = "我" });
            var notices = new StubGroupNoticeRepository();
            var joins = new StubGroupJoinApplyRepository();
            var context = new TestContext
            {
                Snapshot = new VivContextContent { SubjectId = RealmId, UserId = Me }
            };

            var service = new GroupEntryService(context, outbox, groups, members, users, notices, joins);
            return (service, outbox, groups, members, notices, joins);
        }

        [Fact]
        public async Task PublishNotice_管理员能发_普通成员不能()
        {
            var (service, _, _, _, notices, _) = Create(role: 0);

            var denied = await service.PublishNoticeAsync(new PublishNoticeRequest { GroupId = GroupId, Title = "标题", Content = "正文" });
            Assert.False(denied.Code >= 200);
            Assert.Empty(notices.Rows);

            var (manager, _, _, _, managerNotices, _) = Create(role: 1);
            var ok = await manager.PublishNoticeAsync(new PublishNoticeRequest { GroupId = GroupId, Title = " 标题 ", Content = "正文", IsTop = true });

            Assert.True(ok.Code >= 200);
            var row = Assert.Single(managerNotices.Rows);
            Assert.Equal("标题", row.Title);
            Assert.Equal(1, row.IsTop);
            Assert.Equal(Me, row.PublisherUserId);
        }

        [Fact]
        public async Task ApplyJoin_需要验证时只写申请()
        {
            var (service, outbox, _, members, _, joins) = Create();

            var result = await service.ApplyJoinAsync(new JoinGroupRequest { GroupId = GroupId, Remark = "我是同事" });

            Assert.True(result.Code >= 200);
            Assert.Equal("我是同事", Assert.Single(joins.Rows).ApplyRemark);
            Assert.Empty(members.AddedMembers);
            Assert.Empty(outbox.Enqueued);
        }

        [Fact]
        public async Task ApplyJoin_无需验证时直接入群并发成员变更()
        {
            var (service, outbox, groups, members, _, joins) = Create();
            groups.Group!.JoinVerifyType = 0;

            var result = await service.ApplyJoinAsync(new JoinGroupRequest { GroupId = GroupId });

            Assert.True(result.Code >= 200);
            Assert.Empty(joins.Rows);
            Assert.Equal(Me, Assert.Single(members.AddedMembers).UserId);
            var evt = Assert.IsType<MembershipChangedEvent>(Assert.Single(outbox.Enqueued));
            Assert.Equal(MembershipChangeType.Joined, evt.ChangeType);
            Assert.Equal(GroupId, evt.GroupId);
            Assert.Contains(Me, evt.UserIds);
        }

        [Fact]
        public async Task HandleJoin_同意后入群()
        {
            var (service, outbox, _, members, _, joins) = Create();
            joins.Rows.Add(new EtGroupJoinApply
            {
                Id = 8,
                RealmId = RealmId,
                GroupChatId = GroupId,
                ApplyChatUserId = 9,
                Status = 0
            });

            var result = await service.HandleJoinApplyAsync(new HandleJoinApplyRequest { GroupId = GroupId, ApplyId = 8, Accept = true });

            Assert.True(result.Code >= 200);
            Assert.Equal(1, joins.Rows[0].Status);
            Assert.Equal(Me, joins.Rows[0].HandleChatUserId);
            Assert.Equal(9, Assert.Single(members.AddedMembers).UserId);
            Assert.Single(outbox.Enqueued);
        }
    }
}
