using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>软删某个应用下的一条安装包版本。全量上线的要先下线。</summary>
    public class DeleteAppVersionRequest : VivApiRequest
    {
        public long ClientAppId { get; set; }

        public long Id { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (Id <= 0)
                return "请指定版本";
            return base.Validate();
        }
    }
}
