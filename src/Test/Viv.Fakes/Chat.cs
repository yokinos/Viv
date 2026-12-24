using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Entity.Enums;
using Viv.Herta.Core.Entity.Model.Chat;
using Viv.Herta.Core.IRepository;
using Viv.Herta.Core.IService;
using Viv.SignGate.Proxy.Clients;
using Viv.SignGate.Proxy.Contracts;

namespace Viv.Fakes;

/// <summary>IM 自有账号仓储替身。</summary>
public sealed class StubChatUserRepository : IChatUserRepository
{
    public List<EtChatUser> Users { get; set; } = new();

    public long NextChatUserId { get; set; } = 700;

    public Task<EtChatUser?> GetByLoginCodeAsync(long ownerSubjectId, string loginCode)
        => Task.FromResult(Users.FirstOrDefault(x => x.OwnerSubjectId == ownerSubjectId && x.LoginCode == loginCode));

    public Task<EtChatUser?> GetByOwnerAsync(long ownerSubjectId)
        => Task.FromResult(Users.FirstOrDefault(x => x.OwnerSubjectId == ownerSubjectId));

    public Task<EtChatUser?> GetAsync(long realmId, long userId)
        => Task.FromResult(Users.FirstOrDefault(x => x.RealmId == realmId && x.Id == userId));

    public Task<List<EtChatUser>> GetManyAsync(long realmId, IReadOnlyList<long> userIds)
        => Task.FromResult(Users.Where(x => x.RealmId == realmId && userIds.Contains(x.Id)).ToList());

    public Task<long> AddAsync(EtChatUser user)
    {
        var id = NextChatUserId++;
        user.Id = id;
        Users.Add(user);
        return Task.FromResult(id);
    }

    /// <summary>升序更新次数。测试用它断言「旧格式口令登录后确实被重写过」。</summary>
    public int UpdateCalls { get; private set; }

    public Task<bool> UpdateAsync(EtChatUser user)
    {
        UpdateCalls++;

        // 列表里存的就是同一个引用，这里只需保证「按 Id 能找到」，模拟一次成功落库
        var exists = Users.Any(x => x.Id == user.Id);
        if (!exists)
            return Task.FromResult(false);

        return Task.FromResult(true);
    }
}

/// <summary>登录中心客户端替身：记录最后一次签发请求，返回可断言的假令牌。</summary>
public sealed class StubSignGateClient : ISignGateClient
{
    public MintTokenRequest? LastMintRequest { get; private set; }

    /// <summary>签发结果；为 null 时按请求回一个成功结果。</summary>
    public SignGateResult<SignGateTokenOutput>? MintResult { get; set; }

    public string? LastRefreshToken { get; private set; }

    public string? LastLogoutToken { get; private set; }

    /// <summary>刷新结果；为 null 时返回失败。</summary>
    public SignGateResult<SignGateTokenOutput>? RefreshResult { get; set; }

    public bool LogoutResult { get; set; } = true;

    public Task<SignGateResult<SignGateTokenOutput>> MintAsync(MintTokenRequest request, CancellationToken cancellationToken = default)
    {
        LastMintRequest = request;
        if (MintResult is not null) return Task.FromResult(MintResult);

        return Task.FromResult(SignGateResult<SignGateTokenOutput>.Success(new SignGateTokenOutput
        {
            AccessToken = $"token-{request.UserId}",
            AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30),
            RefreshToken = "sid-1.refresh",
            RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
            SessionId = "sid-1",
            Provider = request.Provider,
            UserType = request.UserType,
            UserId = request.UserId,
            AppId = request.AppId,
            SubjectId = request.SubjectId,
            UserName = request.UserName,
        }));
    }

    public Task<SignGateResult<SignGateTokenOutput>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        LastRefreshToken = refreshToken;
        return Task.FromResult(RefreshResult ?? SignGateResult<SignGateTokenOutput>.Failed("登录凭证已失效，请重新登录"));
    }

    public Task<bool> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        LastLogoutToken = refreshToken;
        return Task.FromResult(LogoutResult);
    }
}

/// <summary>会话仓储替身：默认返回一行会话，可关掉模拟「还没有会话」。</summary>
public sealed class StubChatSessionRepository : IChatSessionRepository
{
    public EtChatSession Session { get; set; } = new() { Id = 100 };
    /// <summary>false = 查不到会话</summary>
    public bool SessionExists { get; set; } = true;

    /// <summary>会话列表里该用户自己的单聊行</summary>
    public List<EtChatSession> DirectSessions { get; set; } = new();

    public List<(long SessionId, DateTimeOffset At)> Touched { get; } = new();

    public long? LastTargetId { get; private set; }

    public EmChatReceiverType? LastReceiverType { get; private set; }

    public Task<EtChatSession?> FindAsync(long tenantId, long userId, EmChatReceiverType receiverType, long targetId)
    {
        Record(receiverType, targetId);
        return Task.FromResult(SessionExists ? Session : null);
    }

    public Task<EtChatSession> GetOrCreateAsync(long tenantId, long userId, EmChatReceiverType receiverType, long targetId)
    {
        Record(receiverType, targetId);
        return Task.FromResult(Session);
    }

    public Task<List<EtChatSession>> GetDirectSessionsAsync(long tenantId, long userId)
        => Task.FromResult(DirectSessions);

    /// <summary>单聊两个方向的会话行，预置就返回、不预置就走「建会话」那条路</summary>
    public List<EtChatSession> DirectPair { get; set; } = new();

    public Task<List<EtChatSession>> FindDirectPairAsync(long tenantId, long userA, long userB)
        => Task.FromResult(DirectPair);

    /// <summary>合并更新：一次调用带多行 Id</summary>
    public List<(List<long> SessionIds, DateTimeOffset At)> TouchedMany { get; } = new();

    public Task TouchManyAsync(long realmId, IReadOnlyList<long> sessionIds, DateTimeOffset lastMessageTime)
    {
        TouchedMany.Add(([.. sessionIds], lastMessageTime));
        return Task.CompletedTask;
    }

    public List<(long TargetId, long LastReadMsgId)> LastReadWrites { get; } = new();

    public Task SetLastReadAsync(long tenantId, long userId, EmChatReceiverType receiverType, long targetId, long lastReadMessageId)
    {
        LastReadWrites.Add((targetId, lastReadMessageId));
        return Task.CompletedTask;
    }

    public Task TouchAsync(long realmId, long sessionId, DateTimeOffset lastMessageTime)
    {
        Touched.Add((sessionId, lastMessageTime));
        return Task.CompletedTask;
    }

    private void Record(EmChatReceiverType receiverType, long targetId)
    {
        LastReceiverType = receiverType;
        LastTargetId = targetId;
    }
}

/// <summary>消息仓储替身：记录写入的消息，拉取结果可预设。</summary>
public sealed class StubChatMessageRepository : IChatMessageRepository
{
    public List<ChatMessageEntry> Appended { get; } = new();

    public List<ChatMessageEntry> PullResult { get; set; } = new();

    /// <summary>下一条写入分配的行Id</summary>
    public long NextId { get; set; } = 500;

    public long? LastAfterMessageId { get; private set; }

    public long? LastBeforeMessageId { get; private set; }

    public long? LastTargetId { get; private set; }

    public long? LastUserId { get; private set; }

    public Task<long> AppendAsync(ChatMessageEntry entry)
    {
        var id = NextId++;
        Appended.Add(entry with { Id = id });
        return Task.FromResult(id);
    }

    public Task<List<ChatMessageEntry>> ListAsync(
        long tenantId, EmChatReceiverType receiverType, long userId, long targetId,
        long afterMessageId, long beforeMessageId, int limit)
    {
        LastAfterMessageId = afterMessageId;
        LastBeforeMessageId = beforeMessageId;
        LastUserId = userId;
        LastTargetId = targetId;
        return Task.FromResult(PullResult.Take(limit).ToList());
    }

    /// <summary>GetAsync 的返回值</summary>
    public ChatMessageEntry? Entry { get; set; }

    public List<(long MessageId, DateTimeOffset RecalledAt)> Recalled { get; } = new();

    public Task<ChatMessageEntry?> GetAsync(long tenantId, long messageId, EmChatReceiverType receiverType)
        => Task.FromResult(Entry);

    public Task<bool> RecallAsync(long tenantId, long messageId, EmChatReceiverType receiverType, DateTimeOffset recalledAt)
    {
        Recalled.Add((messageId, recalledAt));
        return Task.FromResult(true);
    }

    /// <summary>预设每个对端的未读条数，未列出的按 0</summary>
    public Dictionary<long, int> UnreadByTarget { get; set; } = new();

    /// <summary>逐会话 count 的调用次数（批量之后应该是 0）</summary>
    public int SingleUnreadCalls { get; private set; }

    /// <summary>批量 count 的调用次数（一次列表请求应该只有一次）</summary>
    public int BatchUnreadCalls { get; private set; }

    public Task<int> CountUnreadAsync(
        long tenantId, EmChatReceiverType receiverType, long userId, long targetId, long lastReadMessageId)
    {
        SingleUnreadCalls++;
        return Task.FromResult(UnreadByTarget.TryGetValue(targetId, out var count) ? count : 0);
    }

    public Task<ChatUnreadCounts> CountUnreadManyAsync(
        long tenantId,
        long userId,
        IReadOnlyDictionary<long, long> directWatermarks,
        IReadOnlyDictionary<long, long> groupWatermarks)
    {
        BatchUnreadCalls++;

        var direct = new Dictionary<long, int>();
        var group = new Dictionary<long, int>();

        foreach (var targetId in directWatermarks.Keys)
        {
            if (UnreadByTarget.TryGetValue(targetId, out var count) && count > 0)
                direct[targetId] = count;
        }

        foreach (var groupId in groupWatermarks.Keys)
        {
            if (UnreadByTarget.TryGetValue(groupId, out var count) && count > 0)
                group[groupId] = count;
        }

        return Task.FromResult(new ChatUnreadCounts(direct, group));
    }
}

/// <summary>群成员仓储替身：成员判定与成员行可预设。</summary>
public sealed class StubChatGroupMemberRepository : IChatGroupMemberRepository
{
    public bool IsMember { get; set; } = true;

    public List<EtGroupChatMember> Memberships { get; set; } = new();

    public Task<List<long>> GetGroupIdsAsync(long tenantId, long userId)
        => Task.FromResult(Memberships.Select(x => x.GroupChatId).ToList());

    public List<EtGroupChatMember> AddedMembers { get; } = new();

    public Task AddMembersAsync(List<EtGroupChatMember> members)
    {
        AddedMembers.AddRange(members);
        return Task.CompletedTask;
    }

    public Task<List<EtGroupChatMember>> GetMembershipsAsync(long tenantId, long userId)
        => Task.FromResult(Memberships);

    public List<(long GroupId, long LastReadMsgId)> LastReadWrites { get; } = new();

    public Task SetLastReadAsync(long tenantId, long groupId, long userId, long lastReadMessageId)
    {
        LastReadWrites.Add((groupId, lastReadMessageId));
        return Task.CompletedTask;
    }

    public Task<bool> IsMemberAsync(long tenantId, long groupId, long userId) => Task.FromResult(IsMember);

    /// <summary>GetMemberAsync 的返回值，用来摆操作者身份</summary>
    public EtGroupChatMember? Operator { get; set; }

    public List<EtGroupChatMember> GroupMembers { get; set; } = new();

    public List<(long GroupId, long UserId)> Removed { get; } = new();

    public Task<EtGroupChatMember?> GetMemberAsync(long tenantId, long groupId, long userId)
        => Task.FromResult(Operator);

    public Task<List<EtGroupChatMember>> GetGroupMembersAsync(long tenantId, long groupId)
        => Task.FromResult(GroupMembers);

    public Task<bool> RemoveMemberAsync(long tenantId, long groupId, long userId, DateTimeOffset quitAt)
    {
        Removed.Add((groupId, userId));
        return Task.FromResult(true);
    }
}

/// <summary>在线态替身：状态可预设，写入动作记录在案。</summary>
public sealed class StubPresenceStore : IPresenceStore
{
    public Dictionary<long, bool?> States { get; set; } = new();

    public List<(long TenantId, long UserId)> OnlineUsers { get; } = new();

    public List<(long TenantId, long UserId)> OfflineUsers { get; } = new();

    public List<(long TenantId, long UserId)> RenewedUsers { get; } = new();

    public Task OnlineAsync(long tenantId, long userId)
    {
        OnlineUsers.Add((tenantId, userId));
        return Task.CompletedTask;
    }

    public Task OfflineAsync(long tenantId, long userId)
    {
        OfflineUsers.Add((tenantId, userId));
        return Task.CompletedTask;
    }

    public Task RenewAsync(long tenantId, long userId)
    {
        RenewedUsers.Add((tenantId, userId));
        return Task.CompletedTask;
    }

    public Task<bool?> IsOnlineAsync(long tenantId, long userId)
        => Task.FromResult(States.TryGetValue(userId, out var state) ? state : null);

    public Task<Dictionary<long, bool?>> IsOnlineAsync(long tenantId, IReadOnlyList<long> userIds)
    {
        var result = new Dictionary<long, bool?>(userIds.Count);
        foreach (var userId in userIds)
            result[userId] = States.TryGetValue(userId, out var state) ? state : null;

        return Task.FromResult(result);
    }
}

/// <summary>群仓储替身：群列表可预设，记录最后消息时间的写入。</summary>
public sealed class StubChatGroupRepository : IChatGroupRepository
{
    public List<EtGroupChat> Groups { get; set; } = new();

    public List<(long GroupId, DateTimeOffset At)> Touched { get; } = new();

    public long NextGroupId { get; set; } = 900;

    public List<EtGroupChat> Created { get; } = new();

    public Task<long> AddAsync(EtGroupChat group)
    {
        var id = NextGroupId++;
        group.Id = id;
        Created.Add(group);
        return Task.FromResult(id);
    }

    public Task TouchLastMessageAsync(long tenantId, long groupId, DateTimeOffset lastMessageAt)
    {
        Touched.Add((groupId, lastMessageAt));
        return Task.CompletedTask;
    }

    /// <summary>GetAsync 的返回值</summary>
    public EtGroupChat? Group { get; set; }

    public Task<EtGroupChat?> GetAsync(long tenantId, long groupId) => Task.FromResult(Group);

    public Task<List<EtGroupChat>> GetListAsync(long tenantId, List<long> groupIds)
        => Task.FromResult(Groups.Where(x => groupIds.Contains(x.Id)).ToList());
}
