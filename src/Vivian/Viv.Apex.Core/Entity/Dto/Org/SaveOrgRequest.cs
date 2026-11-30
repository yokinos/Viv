using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.Org
{
    /// <summary>新增或更新组织。Id 为 0 是新增。编码发出后不可改。层级和路径由上级计算。</summary>
    public class SaveOrgRequest : VivApiRequest
    {
        public long Id { get; set; }

        /// <summary>上级组织。0 表示挂在平台下面。</summary>
        public long ParentId { get; set; }

        [Required]
        [StringLength(100)]
        [DisplayName("组织名称")]
        public string Name { get; set; } = string.Empty;

        [Required]
        [StringLength(64)]
        [DisplayName("组织编码")]
        public string OrgCode { get; set; } = string.Empty;

        [StringLength(800)]
        [DisplayName("Logo")]
        public string? LogoUrl { get; set; }

        public EmOrgType OrgType { get; set; }

        [StringLength(500)]
        [DisplayName("备注")]
        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(Name))
                return "组织名称不能为空";
            if (string.IsNullOrWhiteSpace(OrgCode) || OrgCode.Contains(':'))
                return "组织编码不能为空，也不能包含冒号";
            if (!Enum.IsDefined(OrgType))
                return "组织类型不正确";
            if (ParentId < 0)
                return "上级组织不合法";
            if (Id > 0 && ParentId == Id)
                return "不能把组织挂到自己下面";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
