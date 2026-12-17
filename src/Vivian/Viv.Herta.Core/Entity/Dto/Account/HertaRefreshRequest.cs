using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.Account
{
    /// <summary>刷新令牌请求：转发给登录中心轮换刷新令牌。</summary>
    public class HertaRefreshRequest : VivApiRequest
    {
        [Required]
        [DisplayName("刷新令牌")]
        public string? RefreshToken { get; set; }
    }

    /// <summary>注销请求：吊销登录中心会话。</summary>
    public class HertaLogoutRequest : VivApiRequest
    {
        [Required]
        [DisplayName("刷新令牌")]
        public string? RefreshToken { get; set; }
    }
}
