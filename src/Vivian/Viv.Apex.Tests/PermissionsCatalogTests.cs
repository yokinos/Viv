using System.Linq;
using Viv.Apex.Core;
using Viv.Elysia.Permission;

namespace Viv.Apex.Tests
{
    /// <summary>
    /// <see cref="Permissions"/> 是后台「选权限编码」下拉树的数据源，也是 <c>apex-seed.sql</c> 里
    /// <c>MenuCode</c> / <c>ActionCode</c> 的唯一出处。这里把两件事钉住：树能正确读出来，
    /// 以及每个编码都有中文名 —— 漏标 <c>[PermissionLabel]</c> 前端就会看到一串英文标识符。
    /// </summary>
    public class PermissionsCatalogTests
    {
        private static readonly IReadOnlyList<PermissionCatalogNode> Tree = PermissionCatalog.Build(typeof(Permissions));

        [Fact]
        public void 四个业务分组()
        {
            Assert.Equal(4, Tree.Count);
            Assert.Equal(["应用", "员工与角色", "组织", "版本"], Tree.Select(x => x.Name).ToArray());
            Assert.All(Tree, x => Assert.Equal(EmPermissionKind.Group, x.Kind));
        }

        [Fact]
        public void 每个分组都有编码()
        {
            Assert.All(Tree, group => Assert.NotEmpty(group.Children));
        }

        [Fact]
        public void 编码不重复且都带名称()
        {
            var flat = PermissionCatalog.Flatten(Tree);

            Assert.Equal(flat.Count, flat.Select(x => x.Code).Distinct().Count());
            Assert.All(flat, x =>
            {
                Assert.False(string.IsNullOrWhiteSpace(x.Code));
                Assert.False(string.IsNullOrWhiteSpace(x.Name));
                // 名字回退成标识符说明漏标了特性，这种在前端就是一串英文
                Assert.NotEqual(x.Code, x.Name);
            });
        }

        [Fact]
        public void 带冒号的是动作_不带的是模块()
        {
            var flat = PermissionCatalog.Flatten(Tree);

            Assert.All(flat, x => Assert.Equal(
                x.Code!.Contains(':') ? EmPermissionKind.Action : EmPermissionKind.Module,
                x.Kind));

            // 每组恰好一个模块编码（页面本身），其余都是动作
            foreach (var group in Tree)
            {
                Assert.Single(group.Children, x => x.Kind == EmPermissionKind.Module);
            }
        }

        [Fact]
        public void 模块编码就是页面编码()
        {
            var modules = PermissionCatalog.Flatten(Tree)
                .Where(x => x.Kind == EmPermissionKind.Module)
                .Select(x => x.Code!)
                .ToArray();

            Assert.Equal(["app", "user", "org", "version"], modules);
        }
    }
}
