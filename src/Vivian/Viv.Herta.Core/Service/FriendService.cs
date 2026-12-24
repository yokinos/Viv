using Viv.Contracts.Abstractions;
using Viv.Contracts.Attributes;
using Viv.Engine.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.Entity.Dto.Friend;
using Viv.Herta.Core.Entity.Vo.Friend;
using Viv.Herta.Core.IRepository;
using Viv.Herta.Core.IService;

namespace Viv.Herta.Core.Service
{
    public class FriendService : IFriendService
    {
        private const int ApplyPending = 0;
        private const int ApplyAccepted = 1;
        private const int ApplyRejected = 2;
        private const int RelationFriend = 1;

        private readonly IVivContext _context;
        private readonly IChatUserRepository _users;
        private readonly IChatRelationRepository _relations;
        private readonly IChatFriendApplyRepository _applies;
        private readonly IChatBlackRepository _blacks;

        public FriendService(
            IVivContext context,
            IChatUserRepository users,
            IChatRelationRepository relations,
            IChatFriendApplyRepository applies,
            IChatBlackRepository blacks)
        {
            _context = context;
            _users = users;
            _relations = relations;
            _applies = applies;
            _blacks = blacks;
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> ApplyAsync(FriendApplyRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (request.UserId == userId)
                return VivApiResult.Failed("不能添加自己");

            if (await _users.GetAsync(realmId, request.UserId).ConfigureAwait(false) == null)
                return VivApiResult.Failed("用户不存在");

            if (await _blacks.IsBlockedAsync(realmId, userId, request.UserId).ConfigureAwait(false))
                return VivApiResult.Failed("无法添加该用户");

            if (await IsFriendAsync(realmId, userId, request.UserId).ConfigureAwait(false))
                return VivApiResult.Failed("已经是好友");

            var pending = await _applies.GetPendingAsync(realmId, userId, request.UserId).ConfigureAwait(false);
            if (pending != null)
                return VivApiResult.Success();

            await _applies.AddAsync(new EtChatFriendApply
            {
                RealmId = realmId,
                ApplyChatUserId = userId,
                TargetChatUserId = request.UserId,
                Remark = request.Remark?.Trim(),
                Status = ApplyPending
            }).ConfigureAwait(false);

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> ListIncomingAppliesAsync()
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var applies = await _applies.ListIncomingPendingAsync(realmId, userId).ConfigureAwait(false);
            var names = await NamesAsync(realmId, applies.Select(x => x.ApplyChatUserId)).ConfigureAwait(false);

            var items = applies
                .OrderByDescending(x => x.Id)
                .Select(x =>
                {
                    names.TryGetValue(x.ApplyChatUserId, out var user);
                    return new FriendApplyItemOutput
                    {
                        ApplyId = x.Id,
                        UserId = x.ApplyChatUserId,
                        NickName = user?.NickName,
                        Avatar = user?.Avatar,
                        Remark = x.Remark
                    };
                })
                .ToList();

            return VivApiResult<List<FriendApplyItemOutput>>.Success(items);
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> HandleApplyAsync(HandleFriendApplyRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var apply = await _applies.GetAsync(realmId, request.ApplyId).ConfigureAwait(false);
            if (apply == null || apply.TargetChatUserId != userId)
                return VivApiResult.Failed("申请不存在");

            if (apply.Status != ApplyPending)
                return VivApiResult.Success();

            if (!request.Accept)
            {
                apply.Status = ApplyRejected;
                apply.HandleAt = DateTime.UtcNow;
                await _applies.UpdateAsync(apply).ConfigureAwait(false);
                return VivApiResult.Success();
            }

            if (await _blacks.IsBlockedAsync(realmId, userId, apply.ApplyChatUserId).ConfigureAwait(false))
                return VivApiResult.Failed("无法添加该用户");

            apply.Status = ApplyAccepted;
            apply.HandleAt = DateTime.UtcNow;
            await _applies.UpdateAsync(apply).ConfigureAwait(false);

            await EnsureFriendAsync(realmId, userId, apply.ApplyChatUserId).ConfigureAwait(false);
            await EnsureFriendAsync(realmId, apply.ApplyChatUserId, userId).ConfigureAwait(false);

            var reverse = await _applies.GetPendingAsync(realmId, userId, apply.ApplyChatUserId).ConfigureAwait(false);
            if (reverse != null)
            {
                reverse.Status = ApplyAccepted;
                reverse.HandleAt = apply.HandleAt;
                await _applies.UpdateAsync(reverse).ConfigureAwait(false);
            }

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> ListFriendsAsync()
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var relations = await _relations.ListFriendsAsync(realmId, userId).ConfigureAwait(false);
            var names = await NamesAsync(realmId, relations.Select(x => x.TargetChatUserId)).ConfigureAwait(false);

            var items = relations.Select(x =>
            {
                names.TryGetValue(x.TargetChatUserId, out var user);
                return new FriendItemOutput
                {
                    UserId = x.TargetChatUserId,
                    NickName = user?.NickName,
                    Avatar = user?.Avatar
                };
            }).ToList();

            return VivApiResult<List<FriendItemOutput>>.Success(items);
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> RemoveFriendAsync(FriendUserRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (request.UserId == userId)
                return VivApiResult.Failed("用户不合法");

            await _relations.RemovePairAsync(realmId, userId, request.UserId).ConfigureAwait(false);
            return VivApiResult.Success();
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> AddBlackAsync(FriendUserRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (request.UserId == userId)
                return VivApiResult.Failed("不能拉黑自己");

            if (await _users.GetAsync(realmId, request.UserId).ConfigureAwait(false) == null)
                return VivApiResult.Failed("用户不存在");

            if (await _blacks.GetAsync(realmId, userId, request.UserId).ConfigureAwait(false) == null)
            {
                await _blacks.AddAsync(new EtChatBlack
                {
                    RealmId = realmId,
                    SelfChatUserId = userId,
                    TargetChatUserId = request.UserId,
                    CreateAt = DateTime.UtcNow
                }).ConfigureAwait(false);
            }

            var relation = await _relations.GetAsync(realmId, userId, request.UserId).ConfigureAwait(false);
            if (relation != null && relation.BlackAt == null)
            {
                relation.BlackAt = DateTime.UtcNow;
                await _relations.UpdateAsync(relation).ConfigureAwait(false);
            }

            return VivApiResult.Success();
        }

        [VivUnitOfWork]
        public virtual async Task<VivApiResult> RemoveBlackAsync(FriendUserRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            await _blacks.RemoveAsync(realmId, userId, request.UserId).ConfigureAwait(false);

            var relation = await _relations.GetAsync(realmId, userId, request.UserId).ConfigureAwait(false);
            if (relation != null && relation.BlackAt != null)
            {
                relation.BlackAt = null;
                await _relations.UpdateAsync(relation).ConfigureAwait(false);
            }

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> ListBlackAsync()
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var rows = await _blacks.ListAsync(realmId, userId).ConfigureAwait(false);
            var names = await NamesAsync(realmId, rows.Select(x => x.TargetChatUserId)).ConfigureAwait(false);

            var items = rows.Select(x =>
            {
                names.TryGetValue(x.TargetChatUserId, out var user);
                return new FriendItemOutput
                {
                    UserId = x.TargetChatUserId,
                    NickName = user?.NickName,
                    Avatar = user?.Avatar
                };
            }).ToList();

            return VivApiResult<List<FriendItemOutput>>.Success(items);
        }

        private async Task<bool> IsFriendAsync(long realmId, long userId, long otherUserId)
        {
            var mine = await _relations.GetAsync(realmId, userId, otherUserId).ConfigureAwait(false);
            if (mine is { RelationStatus: RelationFriend })
                return true;

            var theirs = await _relations.GetAsync(realmId, otherUserId, userId).ConfigureAwait(false);
            return theirs is { RelationStatus: RelationFriend };
        }

        private async Task EnsureFriendAsync(long realmId, long selfUserId, long targetUserId)
        {
            var existing = await _relations.GetAsync(realmId, selfUserId, targetUserId).ConfigureAwait(false);
            if (existing != null)
            {
                if (existing.RelationStatus != RelationFriend)
                {
                    existing.RelationStatus = RelationFriend;
                    existing.CreateAt = DateTime.UtcNow;
                    await _relations.UpdateAsync(existing).ConfigureAwait(false);
                }

                return;
            }

            await _relations.AddAsync(new EtChatUserRelation
            {
                RealmId = realmId,
                SelfChatUserId = selfUserId,
                TargetChatUserId = targetUserId,
                RelationStatus = RelationFriend,
                CreateAt = DateTime.UtcNow
            }).ConfigureAwait(false);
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
