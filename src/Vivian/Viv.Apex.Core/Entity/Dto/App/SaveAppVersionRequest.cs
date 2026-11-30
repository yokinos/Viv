using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>新增或更新某个应用的安装包版本。Id 为 0 是新增。数字版本号在应用内唯一，用来比较新旧。</summary>
    public class SaveAppVersionRequest : VivApiRequest
    {
        public long Id { get; set; }

        public long ClientAppId { get; set; }

        public int VersionCode { get; set; }

        [Required]
        [StringLength(32)]
        [DisplayName("展示版本号")]
        public string Version { get; set; } = string.Empty;

        [StringLength(2000)]
        [DisplayName("更新说明")]
        public string? UpdateRemark { get; set; }

        [StringLength(800)]
        [DisplayName("下载地址")]
        public string? DownloadUrl { get; set; }

        public EmClientUpdateType UpdateType { get; set; }

        /// <summary>0 草稿，1 灰度，2 全量，3 下线。</summary>
        public int Status { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (string.IsNullOrWhiteSpace(Version))
                return "展示版本号不能为空";
            if (VersionCode <= 0)
                return "数字版本号必须大于 0";
            if (Status is < 0 or > 3)
                return "版本状态不正确";
            if (!Enum.IsDefined(UpdateType))
                return "更新类型不正确";
            return base.Validate();
        }
    }
}
