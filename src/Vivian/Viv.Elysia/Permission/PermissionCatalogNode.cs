namespace Viv.Elysia.Permission
{
    /// <summary>
    /// 权限目录树的一个节点。由 <see cref="PermissionCatalog"/> 从权限常量反射出来，
    /// 是「代码里声明了哪些编码」的只读快照，<b>不是</b>库里的授权配置。
    /// </summary>
    public class PermissionCatalogNode
    {
        /// <summary>
        /// 权限编码。分组节点为 <c>null</c>（分组只负责归类，本身不参与判定）。
        /// </summary>
        public string? Code { get; set; }

        /// <summary>展示名。优先取 <see cref="Attributes.PermissionLabelAttribute"/>，回退成常量名。</summary>
        public string Name { get; set; } = string.Empty;

        public EmPermissionKind Kind { get; set; }

        public List<PermissionCatalogNode> Children { get; set; } = [];
    }

    /// <summary>
    /// 节点种类。判定口径只有一条：<b>编码带冒号 = 动作</b>，
    /// 对应库里 <c>AtMenuAction.ActionCode</c>；不带冒号 = 页面 / 模块，
    /// 对应 <c>AtMenu.MenuCode</c>。
    /// </summary>
    public enum EmPermissionKind : byte
    {
        /// <summary>分组。代码里的常量声明类，库里没有对应行。</summary>
        Group = 0,

        /// <summary>页面 / 模块权限（不带冒号）。</summary>
        Module = 1,

        /// <summary>操作权限（带冒号）。</summary>
        Action = 2
    }
}
