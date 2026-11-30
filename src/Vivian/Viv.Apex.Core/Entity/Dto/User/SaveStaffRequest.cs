using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.User
{
    /// <summary>新增或更新平台员工。Id 为 0 是新增。口令只在新增或重置时提交。</summary>
    public class SaveStaffRequest : VivApiRequest
    {
        /// <summary>用户 Id。0 表示新增。</summary>
        public long Id { get; set; }

        /// <summary>登录名。</summary>
        [Required]
        [StringLength(100)]
        [DisplayName("登录名")]
        public string Name { get; set; } = string.Empty;

        /// <summary>昵称，可空。</summary>
        [StringLength(100)]
        [DisplayName("昵称")]
        public string? NickName { get; set; }

        /// <summary>手机号。</summary>
        [Required]
        [StringLength(20)]
        [DisplayName("手机号")]
        public string Phone { get; set; } = string.Empty;

        /// <summary>口令。新增必填，更新留空表示不改。</summary>
        [StringLength(64)]
        [DisplayName("口令")]
        public string? Password { get; set; }

        /// <summary>启用或停用。</summary>
        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(Name))
                return "登录名不能为空";
            if (string.IsNullOrWhiteSpace(Phone))
                return "手机号不能为空";
            var password = Password?.Trim();
            if ((Id <= 0 || !string.IsNullOrEmpty(password)) && (password?.Length ?? 0) < 6)
                return "口令至少 6 位";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
