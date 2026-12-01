using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Vo.User
{
    /// <summary>一个角色能勾的应用、菜单和动作，以及当前已勾的位。</summary>
    public class RoleGrantsOutput
    {
        public long RoleId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string RoleCode { get; set; } = string.Empty;

        public List<RoleAppGrant> Apps { get; set; } = [];
    }

    public class RoleAppGrant
    {
        public long ClientAppId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string AppKey { get; set; } = string.Empty;

        public bool Included { get; set; }

        public List<int> MenuBitIndexes { get; set; } = [];

        public List<int> ActionBitIndexes { get; set; } = [];

        public List<RoleMenuOption> Menus { get; set; } = [];

        public List<RoleActionOption> Actions { get; set; } = [];
    }

    public class RoleMenuOption
    {
        public long Id { get; set; }

        public long ParentId { get; set; }

        public string Title { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }

    public class RoleActionOption
    {
        public long Id { get; set; }

        public long MenuId { get; set; }

        public string Name { get; set; } = string.Empty;

        public int BitIndex { get; set; }

        public EmStatus Status { get; set; }
    }
}
