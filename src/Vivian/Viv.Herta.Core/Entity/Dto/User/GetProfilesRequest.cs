using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.User
{
    /// <summary>按用户 Id 批量取资料。会话列表的单聊不带名字，客户端拿 TargetId 来这里查。</summary>
    public class GetProfilesRequest : VivApiRequest
    {
        [Required]
        [DisplayName("用户")]
        public List<long> UserIds { get; set; } = [];
    }
}
