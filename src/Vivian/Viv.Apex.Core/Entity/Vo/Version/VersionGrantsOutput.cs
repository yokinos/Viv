using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.Version
{
    /// <summary>一个版本能勾的应用、菜单和动作，以及当前已勾的位。</summary>
    public class VersionGrantsOutput
    {
        public long VersionId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public List<VersionAppGrant> Apps { get; set; } = [];
    }

    public class VersionAppGrant
    {
        public long ClientAppId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string AppKey { get; set; } = string.Empty;

        public bool Included { get; set; }

        public List<int> MenuBitIndexes { get; set; } = [];

        public List<int> ActionBitIndexes { get; set; } = [];

        public List<VersionMenuOption> Menus { get; set; } = [];

        public List<VersionActionOption> Actions { get; set; } = [];
    }

    public class VersionMenuOption
    {
        public long Id { get; set; }

        public long ParentId { get; set; }

        public string Title { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }

    public class VersionActionOption
    {
        public long Id { get; set; }

        public long MenuId { get; set; }

        public string Name { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }
}
