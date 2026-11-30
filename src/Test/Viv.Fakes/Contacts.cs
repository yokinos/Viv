using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;

namespace Viv.Fakes;

public sealed class StubChatRelationRepository : IChatRelationRepository
{
    public List<EtChatUserRelation> Rows { get; } = [];

    public Task<EtChatUserRelation?> GetAsync(long realmId, long selfUserId, long targetUserId)
        => Task.FromResult(Rows.FirstOrDefault(x =>
            x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId && !x.IsDeleted));

    public Task<List<EtChatUserRelation>> ListFriendsAsync(long realmId, long selfUserId)
        => Task.FromResult(Rows.Where(x =>
            x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.RelationStatus == 1 && x.BlackAt == null && !x.IsDeleted).ToList());

    public Task AddAsync(EtChatUserRelation relation)
    {
        relation.Id = Rows.Count + 1;
        Rows.Add(relation);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(EtChatUserRelation relation) => Task.CompletedTask;

    public Task RemovePairAsync(long realmId, long userId, long otherUserId)
    {
        foreach (var row in Rows.Where(x =>
                     x.RealmId == realmId
                     && ((x.SelfChatUserId == userId && x.TargetChatUserId == otherUserId)
                         || (x.SelfChatUserId == otherUserId && x.TargetChatUserId == userId))))
        {
            row.IsDeleted = true;
        }

        return Task.CompletedTask;
    }
}

public sealed class StubChatFriendApplyRepository : IChatFriendApplyRepository
{
    public List<EtChatFriendApply> Rows { get; } = [];

    private long _nextId = 1;

    public Task<EtChatFriendApply?> GetAsync(long realmId, long applyId)
        => Task.FromResult(Rows.FirstOrDefault(x => x.RealmId == realmId && x.Id == applyId));

    public Task<EtChatFriendApply?> GetPendingAsync(long realmId, long applyUserId, long targetUserId)
        => Task.FromResult(Rows.FirstOrDefault(x =>
            x.RealmId == realmId && x.ApplyChatUserId == applyUserId && x.TargetChatUserId == targetUserId && x.Status == 0));

    public Task<List<EtChatFriendApply>> ListIncomingPendingAsync(long realmId, long targetUserId)
        => Task.FromResult(Rows.Where(x => x.RealmId == realmId && x.TargetChatUserId == targetUserId && x.Status == 0).ToList());

    public Task AddAsync(EtChatFriendApply apply)
    {
        apply.Id = _nextId++;
        Rows.Add(apply);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(EtChatFriendApply apply) => Task.CompletedTask;
}

public sealed class StubChatBlackRepository : IChatBlackRepository
{
    public List<EtChatBlack> Rows { get; } = [];

    /// <summary>为 true 时一律视为已拉黑，单聊发送测试用它，不必摆行。</summary>
    public bool Blocked { get; set; }

    public Task<bool> IsBlockedAsync(long realmId, long userId, long otherUserId)
    {
        if (Blocked)
            return Task.FromResult(true);

        var hit = Rows.Any(x =>
            x.RealmId == realmId
            && !x.IsDeleted
            && ((x.SelfChatUserId == userId && x.TargetChatUserId == otherUserId)
                || (x.SelfChatUserId == otherUserId && x.TargetChatUserId == userId)));

        return Task.FromResult(hit);
    }

    public Task<EtChatBlack?> GetAsync(long realmId, long selfUserId, long targetUserId)
        => Task.FromResult(Rows.FirstOrDefault(x =>
            x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId && !x.IsDeleted));

    public Task<List<EtChatBlack>> ListAsync(long realmId, long selfUserId)
        => Task.FromResult(Rows.Where(x => x.RealmId == realmId && x.SelfChatUserId == selfUserId && !x.IsDeleted).ToList());

    public Task AddAsync(EtChatBlack row)
    {
        row.Id = Rows.Count + 1;
        Rows.Add(row);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(long realmId, long selfUserId, long targetUserId)
    {
        var row = Rows.FirstOrDefault(x =>
            x.RealmId == realmId && x.SelfChatUserId == selfUserId && x.TargetChatUserId == targetUserId && !x.IsDeleted);
        if (row != null)
            row.IsDeleted = true;

        return Task.CompletedTask;
    }
}

public sealed class StubGroupNoticeRepository : IGroupNoticeRepository
{
    public List<EtGroupChatNotice> Rows { get; } = [];

    private long _nextId = 1;

    public Task<EtGroupChatNotice?> GetAsync(long realmId, long groupId, long noticeId)
        => Task.FromResult(Rows.FirstOrDefault(x => x.RealmId == realmId && x.GroupChatId == groupId && x.Id == noticeId && !x.IsDeleted));

    public Task<List<EtGroupChatNotice>> ListAsync(long realmId, long groupId)
        => Task.FromResult(Rows.Where(x => x.RealmId == realmId && x.GroupChatId == groupId && !x.IsDeleted).ToList());

    public Task AddAsync(EtGroupChatNotice notice)
    {
        notice.Id = _nextId++;
        Rows.Add(notice);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(long realmId, long groupId, long noticeId)
    {
        var row = Rows.FirstOrDefault(x => x.RealmId == realmId && x.GroupChatId == groupId && x.Id == noticeId);
        if (row != null)
            row.IsDeleted = true;

        return Task.CompletedTask;
    }
}

public sealed class StubGroupJoinApplyRepository : IGroupJoinApplyRepository
{
    public List<EtGroupJoinApply> Rows { get; } = [];

    private long _nextId = 1;

    public Task<EtGroupJoinApply?> GetAsync(long realmId, long applyId)
        => Task.FromResult(Rows.FirstOrDefault(x => x.RealmId == realmId && x.Id == applyId));

    public Task<EtGroupJoinApply?> GetPendingAsync(long realmId, long groupId, long applyUserId)
        => Task.FromResult(Rows.FirstOrDefault(x =>
            x.RealmId == realmId && x.GroupChatId == groupId && x.ApplyChatUserId == applyUserId && x.Status == 0));

    public Task<List<EtGroupJoinApply>> ListPendingAsync(long realmId, long groupId)
        => Task.FromResult(Rows.Where(x => x.RealmId == realmId && x.GroupChatId == groupId && x.Status == 0).ToList());

    public Task AddAsync(EtGroupJoinApply apply)
    {
        apply.Id = _nextId++;
        Rows.Add(apply);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(EtGroupJoinApply apply) => Task.CompletedTask;
}
