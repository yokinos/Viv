using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.Version
{
    /// <summary>
    /// 新增或更新售卖版本，并替换它绑定的应用。Id 为 0 是新增。编码发出后不可改。
    /// 每个应用带上勾选的菜单 Id 和动作 Id，保存时写入关联表的掩码。空列表表示不绑定任何应用。
    /// 已购买的客户下次登录按当前关联生效。
    /// </summary>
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

        /// <summary>这个版本当前包含的应用、菜单和动作。不在列表里的应用会被拿掉。</summary>
        public List<VersionAppInput> Apps { get; set; } = [];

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
            if (Apps is null || Apps.Any(app => app is null || app.ClientAppId <= 0))
                return "请指定应用";
            if (Apps.Select(app => app.ClientAppId).Distinct().Count() != Apps.Count)
                return "同一个应用不能绑两次";
            if (Apps.Any(app => HasBadId(app.MenuIds) || HasBadId(app.ActionIds)))
                return "权限不正确";
            if (Apps.Any(app => app.MenuIds.Distinct().Count() != app.MenuIds.Count))
                return "同一个菜单不能选两次";
            if (Apps.Any(app => app.ActionIds.Distinct().Count() != app.ActionIds.Count))
                return "同一个动作不能选两次";
            return base.Validate();
        }

        private static bool HasBadId(List<long>? ids) => ids is null || ids.Any(id => id <= 0);
    }

    /// <summary>一个版本在某个应用上勾选的菜单和动作。</summary>
    public class VersionAppInput
    {
        public long ClientAppId { get; set; }

        public List<long> MenuIds { get; set; } = [];

        public List<long> ActionIds { get; set; } = [];
    }
}
