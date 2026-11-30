using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Herta.Core.Entity.Dto.User
{
    /// <summary>
    /// 改自己的资料。字段为 null 表示不改；头像和签名传空串表示清空。昵称不能清空。
    /// </summary>
    public class UpdateProfileRequest : VivApiRequest
    {
        [StringLength(100)]
        [DisplayName("昵称")]
        public string? NickName { get; set; }

        [StringLength(200)]
        [DisplayName("个性签名")]
        public string? Signature { get; set; }

        [StringLength(255)]
        [DisplayName("头像")]
        public string? Avatar { get; set; }
    }
}
