using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.Org
{
    /// <summary>替换一个组织能卖的版本和点数。已用点数不能超过新的总数，用过的版本不能直接收回。</summary>
    public class SaveOrgSellRightsRequest : VivApiRequest
    {
        public long OrgId { get; set; }

        public List<OrgSellRightInput> Versions { get; set; } = [];

        public override string Validate()
        {
            if (OrgId <= 0)
                return "请指定组织";
            if (Versions is null || Versions.Any(item => item is null || item.SystemVersionId <= 0))
                return "请指定版本";
            if (Versions.Select(item => item.SystemVersionId).Distinct().Count() != Versions.Count)
                return "同一个版本不能绑两次";
            if (Versions.Any(item => item.TotalPoints < 0))
                return "授权点数不能为负";
            return base.Validate();
        }
    }

    public class OrgSellRightInput
    {
        public long SystemVersionId { get; set; }

        public int TotalPoints { get; set; }

        [StringLength(500)]
        public string? Remark { get; set; }
    }
}
