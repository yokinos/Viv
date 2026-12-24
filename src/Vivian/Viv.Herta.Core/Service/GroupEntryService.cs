using Viv.Contracts.Abstractions;
using Viv.Contracts.Attributes;
using Viv.Engine.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.EventContracts.Herta;
using Viv.Herta.Core.Entity.Dto.Chat;
using Viv.Herta.Core.Entity.Vo.Chat;
using Viv.Herta.Core.IRepository;
using Viv.Herta.Core.IService;
using Viv.Skirk.Outbox;

namespace Viv.Herta.Core.Service
{
    public class GroupEntryService : IGroupEntryService
    {
        private const int MemberRole = 0;
        private const int AdminRole = 1;
        private const int OwnerRole = 2;
        private const int JoinOpen = 0;
        private const int ApplyPending = 0;
        private const int ApplyAccepted = 1;
        private const int ApplyRejected = 2;

        private readonly IVivContext _context;
        private readonly IVivOutbox _outbox;
        private readonly IChatGroupRepository _groups;
        private readonly IChatGroupMemberRepository _members;
        private readonly IChatUserRepository _users;
        private readonly IGroupNoticeRepository _notices;
        private readonly IGroupJoinApplyRepository _joins;

        public GroupEntryService(
            IVivContext context,
            IVivOutbox outbox,
            IChatGroupRepository groups,
            IChatGroupMemberRepository members,
            IChatUserRepository users,
            IGroupNoticeRepository notices,
            IGroupJoinApplyRepository joins)
        {
            _context = context;
            _outbox = outbox;
            _groups = groups;
            _members = members;
            _users = users;
            _notices = notices;
            _joins = joins;
        }

        public async Task<VivApiResult> ListNoticesAsync(long groupId)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (await _members.GetMemberAsync(realmId, groupId, userId).ConfigureAwait(false) == null)
                return VivApiResult.Failed("不在该群");

            var now = DateTime.UtcNow;
            var notices = await _notices.ListAsync(realmId, groupId).ConfigureAwait(false);
            var items = notices
                .Where(x => x.EndAt == null || x.EndAt > now)
                .OrderByDescending(x => x.IsTop)
                .ThenByDescending(x => x.Id)
                .Select(x => new GroupNoticeItemOutput
                {
                    NoticeId = x.Id,
                    PublisherUserId = x.PublisherUserId,
                    Title = x.Title,
                    Content = x.Content,
                    IsTop = x.IsTop == 1,
                    StartAt = x.StartAt,
                    EndAt = x.EndAt
                })
                .ToList();

            return VivApiResult<List<GroupNoticeItemOutput>>.Success(items);
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> PublishNoticeAsync(PublishNoticeRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var title = request.Title?.Trim();
            var content = request.Content?.Trim();
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(content))
                return VivApiResult.Failed("公告不能为空");

            if (!await IsManagerAsync(realmId, request.GroupId, userId).ConfigureAwait(false))
                return VivApiResult.Failed("没有发布权限");

            await _notices.AddAsync(new EtGroupChatNotice
            {
                RealmId = realmId,
                GroupChatId = request.GroupId,
                PublisherUserId = userId,
                Title = title,
                Content = content,
                IsTop = request.IsTop ? 1 : 0,
                StartAt = DateTime.UtcNow
            }).ConfigureAwait(false);

            return VivApiResult.Success();
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> DeleteNoticeAsync(DeleteNoticeRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (!await IsManagerAsync(realmId, request.GroupId, userId).ConfigureAwait(false))
                return VivApiResult.Failed("没有删除权限");

            var notice = await _notices.GetAsync(realmId, request.GroupId, request.NoticeId).ConfigureAwait(false);
            if (notice == null)
                return VivApiResult.Success();

            await _notices.RemoveAsync(realmId, request.GroupId, request.NoticeId).ConfigureAwait(false);
            return VivApiResult.Success();
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> ApplyJoinAsync(JoinGroupRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var group = await _groups.GetAsync(realmId, request.GroupId).ConfigureAwait(false);
            if (group == null)
                return VivApiResult.Failed("群不存在");

            if (await _members.IsMemberAsync(realmId, request.GroupId, userId).ConfigureAwait(false))
                return VivApiResult.Success();

            var members = await _members.GetGroupMembersAsync(realmId, request.GroupId).ConfigureAwait(false);
            if (members.Count >= group.MaxMemberCount)
                return VivApiResult.Failed($"群成员不能超过 {group.MaxMemberCount} 人");

            // 0 是无需验证，直接入群。其它值都要等管理员同意
            if (group.JoinVerifyType == JoinOpen)
            {
                await AddMemberAsync(realmId, request.GroupId, userId).ConfigureAwait(false);
                return VivApiResult.Success();
            }

            if (await _joins.GetPendingAsync(realmId, request.GroupId, userId).ConfigureAwait(false) != null)
                return VivApiResult.Success();

            await _joins.AddAsync(new EtGroupJoinApply
            {
                RealmId = realmId,
                GroupChatId = request.GroupId,
                ApplyChatUserId = userId,
                ApplyRemark = request.Remark?.Trim(),
                Status = ApplyPending,
                CreateAt = DateTime.UtcNow
            }).ConfigureAwait(false);

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> ListJoinAppliesAsync(long groupId)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (!await IsManagerAsync(realmId, groupId, userId).ConfigureAwait(false))
                return VivApiResult.Failed("没有查看权限");

            var applies = await _joins.ListPendingAsync(realmId, groupId).ConfigureAwait(false);
            var names = await NamesAsync(realmId, applies.Select(x => x.ApplyChatUserId)).ConfigureAwait(false);

            var items = applies
                .OrderByDescending(x => x.Id)
                .Select(x =>
                {
                    names.TryGetValue(x.ApplyChatUserId, out var user);
                    return new JoinApplyItemOutput
                    {
                        ApplyId = x.Id,
                        UserId = x.ApplyChatUserId,
                        NickName = user?.NickName,
                        Avatar = user?.Avatar,
                        Remark = x.ApplyRemark
                    };
                })
                .ToList();

            return VivApiResult<List<JoinApplyItemOutput>>.Success(items);
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> HandleJoinApplyAsync(HandleJoinApplyRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (!await IsManagerAsync(realmId, request.GroupId, userId).ConfigureAwait(false))
                return VivApiResult.Failed("没有处理权限");

            var apply = await _joins.GetAsync(realmId, request.ApplyId).ConfigureAwait(false);
            if (apply == null || apply.GroupChatId != request.GroupId)
                return VivApiResult.Failed("申请不存在");

            if (apply.Status != ApplyPending)
                return VivApiResult.Success();

            if (!request.Accept)
            {
                apply.Status = ApplyRejected;
                apply.HandleChatUserId = userId;
                apply.HandleAt = DateTime.UtcNow;
                await _joins.UpdateAsync(apply).ConfigureAwait(false);
                return VivApiResult.Success();
            }

            var group = await _groups.GetAsync(realmId, request.GroupId).ConfigureAwait(false);
            if (group == null)
                return VivApiResult.Failed("群不存在");

            if (!await _members.IsMemberAsync(realmId, request.GroupId, apply.ApplyChatUserId).ConfigureAwait(false))
            {
                var members = await _members.GetGroupMembersAsync(realmId, request.GroupId).ConfigureAwait(false);
                if (members.Count >= group.MaxMemberCount)
                    return VivApiResult.Failed($"群成员不能超过 {group.MaxMemberCount} 人");

                await AddMemberAsync(realmId, request.GroupId, apply.ApplyChatUserId).ConfigureAwait(false);
            }

            apply.Status = ApplyAccepted;
            apply.HandleChatUserId = userId;
            apply.HandleAt = DateTime.UtcNow;
            await _joins.UpdateAsync(apply).ConfigureAwait(false);
            return VivApiResult.Success();
        }

        private async Task AddMemberAsync(long realmId, long groupId, long userId)
        {
            var now = DateTimeOffset.UtcNow;
            await _members.AddMembersAsync(
            [
                new EtGroupChatMember
                {
                    RealmId = realmId,
                    GroupChatId = groupId,
                    UserId = userId,
                    MemberRole = MemberRole,
                    JoinAt = now
                }
            ]).ConfigureAwait(false);

            await _outbox.EnqueueAsync(new MembershipChangedEvent
            {
                RealmId = realmId,
                GroupId = groupId,
                UserIds = [userId],
                ChangeType = MembershipChangeType.Joined
            }).ConfigureAwait(false);
        }

        private async Task<bool> IsManagerAsync(long realmId, long groupId, long userId)
        {
            var member = await _members.GetMemberAsync(realmId, groupId, userId).ConfigureAwait(false);
            return member != null && member.MemberRole is OwnerRole or AdminRole;
        }

        private async Task<Dictionary<long, EtChatUser>> NamesAsync(long realmId, IEnumerable<long> userIds)
        {
            var ids = userIds.Where(x => x > 0).Distinct().ToList();
            if (ids.Count == 0)
                return [];

            var users = await _users.GetManyAsync(realmId, ids).ConfigureAwait(false);
            return users.ToDictionary(x => x.Id);
        }

        private bool TryGetIdentity(out long realmId, out long userId)
        {
            realmId = _context.SubjectId;
            userId = _context.UserId;
            return realmId > 0 && userId > 0;
        }
    }
}
