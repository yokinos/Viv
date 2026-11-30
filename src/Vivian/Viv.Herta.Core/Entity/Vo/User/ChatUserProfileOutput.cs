namespace Viv.Herta.Core.Entity.Vo.User
{
    /// <summary>
    /// 给别人看的资料。只有展示字段，不含登录账号和口令。
    /// </summary>
    public class ChatUserProfileOutput
    {
        public long UserId { get; set; }

        public string? NickName { get; set; }

        public string? Avatar { get; set; }

        public string? Signature { get; set; }
    }
}
