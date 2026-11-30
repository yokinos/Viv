using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>新增或更新应用配置。Id 为 0 是新增。Key 在应用内唯一。</summary>
    public class SaveAppSettingRequest : VivApiRequest
    {
        public long Id { get; set; }

        public long ClientAppId { get; set; }

        public long GroupId { get; set; }

        [Required]
        [StringLength(128)]
        [DisplayName("配置键")]
        public string ConfigKey { get; set; } = string.Empty;

        public string? ConfigValue { get; set; }

        [Required]
        [StringLength(100)]
        [DisplayName("名称")]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        [DisplayName("说明")]
        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (string.IsNullOrWhiteSpace(ConfigKey))
                return "配置键不能为空";
            if (string.IsNullOrWhiteSpace(Name))
                return "配置名称不能为空";
            if (GroupId < 0)
                return "配置分组不正确";
            if (!Enum.IsDefined(Status))
                return "状态不正确";
            return base.Validate();
        }
    }
}
