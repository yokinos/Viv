namespace Viv.Apex.Core.Entity.Vo.Menu
{
    /// <summary>
    /// 应用权限树的一个节点。目录和页面的 <see cref="Id"/> 是菜单 Id，动作的 <see cref="Id"/> 是动作 Id。
    /// </summary>
    public class NodeItem
    {
        public long Id { get; set; }

        public string Title { get; set; } = string.Empty;

        /// <summary>目录、页面或动作。动作只挂在页面下面。</summary>
        public EmPermissionNodeKind Kind { get; set; }

        public List<NodeItem> Children { get; set; } = [];
    }

    public enum EmPermissionNodeKind : byte
    {
        Directory = 0,
        Page = 1,
        Action = 2
    }
}
