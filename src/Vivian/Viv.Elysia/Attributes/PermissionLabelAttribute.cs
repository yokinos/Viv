namespace Viv.Elysia.Attributes
{
    /// <summary>
    /// 权限编码的展示名。标在权限常量的声明类（分组）或常量字段上，
    /// 由 <see cref="Permission.PermissionCatalog"/> 反射读取，用于后台「选权限编码」的下拉树。
    ///
    /// <para>不标也能用，名字回退成类型名 / 常量名 —— 但那串英文标识是给编译器看的，
    /// 不是给配权限的人看的。凡是会出现在后台界面上的编码，都该标上。</para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class PermissionLabelAttribute : Attribute
    {
        /// <param name="name">展示名，不能为空。</param>
        public PermissionLabelAttribute(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("权限展示名不能为空。", nameof(name));
            }

            Name = name.Trim();
        }

        public string Name { get; }
    }
}
