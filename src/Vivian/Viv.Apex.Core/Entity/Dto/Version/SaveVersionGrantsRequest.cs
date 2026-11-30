using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.Version
{
    /// <summary>替换一个版本绑定的应用和权限位。不在列表里的应用会被拿掉。</summary>
    public class SaveVersionGrantsRequest : VivApiRequest
    {
        public long VersionId { get; set; }

        public List<VersionAppGrantInput> Apps { get; set; } = [];

        public override string Validate()
        {
            if (VersionId <= 0)
                return "请指定版本";
            if (Apps is null || Apps.Any(app => app is null || app.ClientAppId <= 0))
                return "请指定应用";
            if (Apps.Select(app => app.ClientAppId).Distinct().Count() != Apps.Count)
                return "同一个应用不能绑两次";
            if (Apps.Any(app => HasNegative(app.MenuBitIndexes) || HasNegative(app.ActionBitIndexes)))
                return "权限位不正确";
            return base.Validate();
        }

        private static bool HasNegative(List<int>? bits) => bits?.Any(bit => bit < 0) == true;
    }

    public class VersionAppGrantInput
    {
        public long ClientAppId { get; set; }

        public List<int> MenuBitIndexes { get; set; } = [];

        public List<int> ActionBitIndexes { get; set; } = [];
    }
}
