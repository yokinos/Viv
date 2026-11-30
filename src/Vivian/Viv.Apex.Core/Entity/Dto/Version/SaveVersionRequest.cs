using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.Version
{
    /// <summary>新增或更新售卖版本。Id 为 0 是新增。编码发出后不可改。</summary>
    public class SaveVersionRequest : VivApiRequest
    {
        public long Id { get; set; }

        [Required]
        [StringLength(100)]
        [DisplayName("版本名称")]
        public string Name { get; set; } = string.Empty;

        [Required]
        [StringLength(64)]
        [DisplayName("版本编码")]
        public string Code { get; set; } = string.Empty;

        /// <summary>建议零售价，单位分。</summary>
        public long Price { get; set; }

        /// <summary>有效天数。0 表示永久。</summary>
        public int ValidDays { get; set; }

        [StringLength(2000)]
        [DisplayName("介绍")]
        public string? Description { get; set; }

        [StringLength(500)]
        [DisplayName("备注")]
        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(Name))
                return "版本名称不能为空";
            if (string.IsNullOrWhiteSpace(Code) || Code.Contains(':'))
                return "版本编码不能为空，也不能包含冒号";
            if (Price < 0)
                return "价格不能为负";
            if (ValidDays < 0)
                return "有效天数不能为负";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
