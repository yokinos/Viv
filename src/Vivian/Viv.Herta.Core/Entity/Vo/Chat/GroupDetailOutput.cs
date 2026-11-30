namespace Viv.Herta.Core.Entity.Vo.Chat
{
    /// <summary>群资料。只有群成员查得到。</summary>
    public class GroupDetailOutput
    {
        public long GroupId { get; set; }

        public string? Name { get; set; }

        public string? AvatarUrl { get; set; }

        public string? Description { get; set; }

        public long OwnerUserId { get; set; }

        public int MemberCount { get; set; }

        public int MaxMemberCount { get; set; }

        /// <summary>0 无需验证，1 需要管理员同意</summary>
        public int JoinVerifyType { get; set; }

        public bool AllowMemberInvite { get; set; }

        public bool AllMute { get; set; }
    }
}
