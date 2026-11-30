using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.Org
{
    public class OrgSellRightsOutput
    {
        public long OrgId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string OrgCode { get; set; } = string.Empty;

        public List<OrgSellRightItem> Versions { get; set; } = [];
    }

    public class OrgSellRightItem
    {
        public long SystemVersionId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public EmStatus Status { get; set; }

        public bool Included { get; set; }

        public int TotalPoints { get; set; }

        public int UsedPoints { get; set; }

        public string? Remark { get; set; }
    }
}
