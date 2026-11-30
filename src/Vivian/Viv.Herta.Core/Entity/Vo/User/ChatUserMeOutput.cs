namespace Viv.Herta.Core.Entity.Vo.User
{
    /// <summary>当前登录账号的资料。登录账号只在这里返回，批量查询不带。</summary>
    public class ChatUserMeOutput
    {
        public long UserId { get; set; }

        public string? LoginCode { get; set; }

        public string? NickName { get; set; }

        public string? Avatar { get; set; }

        public string? Signature { get; set; }
    }
}
