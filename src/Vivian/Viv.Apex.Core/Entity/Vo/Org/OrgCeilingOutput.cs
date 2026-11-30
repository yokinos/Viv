using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.Org
{
    public class OrgCeilingOutput
    {
        public long OrgId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string OrgCode { get; set; } = string.Empty;

        public List<OrgAppCeiling> Apps { get; set; } = [];
    }

    public class OrgAppCeiling
    {
        public long ClientAppId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string AppKey { get; set; } = string.Empty;

        public bool Included { get; set; }

        public List<int> MenuBitIndexes { get; set; } = [];

        public List<int> ActionBitIndexes { get; set; } = [];

        public List<OrgMenuOption> Menus { get; set; } = [];

        public List<OrgActionOption> Actions { get; set; } = [];
    }

    public class OrgMenuOption
    {
        public long Id { get; set; }

        public long ParentId { get; set; }

        public string Title { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }

    public class OrgActionOption
    {
        public long Id { get; set; }

        public long MenuId { get; set; }

        public string Name { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }
}
