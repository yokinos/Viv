using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.User
{
    /// <summary>新增或更新平台角色。Id 为 0 是新增。</summary>
    public class SaveRoleRequest : VivApiRequest
    {
        /// <summary>角色 Id。0 表示新增。</summary>
        public long Id { get; set; }

        /// <summary>角色名称。</summary>
        [Required]
        [StringLength(100)]
        [DisplayName("角色名称")]
        public string Name { get; set; } = string.Empty;

        /// <summary>角色编码，同一类用户内唯一。</summary>
        [Required]
        [StringLength(64)]
        [DisplayName("角色编码")]
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>备注，可空。</summary>
        [StringLength(500)]
        [DisplayName("备注")]
        public string? Remark { get; set; }

        /// <summary>启用或停用。</summary>
        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(Name))
                return "角色名称不能为空";
            if (string.IsNullOrWhiteSpace(RoleCode) || RoleCode.Contains(':'))
                return "角色编码不能为空，也不能包含冒号";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
