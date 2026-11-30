using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.Org
{
    public class OrgListItem
    {
        public long Id { get; set; }

        public long ParentId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string OrgCode { get; set; } = string.Empty;

        public string? ParentName { get; set; }

        public int Level { get; set; }

        public string? LogoUrl { get; set; }

        public EmOrgType OrgType { get; set; }

        public string? Remark { get; set; }

        public EmStatus Status { get; set; }

        public int ChildCount { get; set; }
    }
}
