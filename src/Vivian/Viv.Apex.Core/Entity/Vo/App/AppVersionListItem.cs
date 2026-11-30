using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.App
{
    /// <summary>安装包版本行。</summary>
    public class AppVersionListItem
    {
        public long Id { get; set; }

        public long ClientAppId { get; set; }

        public int VersionCode { get; set; }

        public string Version { get; set; } = string.Empty;

        public string? UpdateRemark { get; set; }

        public string? DownloadUrl { get; set; }

        public EmClientUpdateType UpdateType { get; set; }

        /// <summary>0 草稿，1 灰度，2 全量，3 下线。</summary>
        public int Status { get; set; }
    }
}
