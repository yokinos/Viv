using System;
using System.Collections.Generic;
using System.Linq;
using Viv.Elysia.Attributes;
using Viv.Elysia.Permission;

namespace Viv.Elysia.Tests
{
    /// <summary>
    /// 把权限常量反射成树。约定只有两条：<c>public const string</c> 是叶子，公开嵌套类是分组；
    /// 编码带冒号即动作，不带即模块。名字取 <see cref="PermissionLabelAttribute"/>，没有就回退标识符。
    /// </summary>
    public class PermissionCatalogTests
    {
        #region 被测数据

        /// <summary>根上直接挂常量 + 若干分组，覆盖「扁平」和「分组」两种写法。</summary>
        public static class Samples
        {
            [PermissionLabel("根级编码")]
            public const string RootLevel = "root";

            [PermissionLabel("应用")]
            public static class App
            {
                [PermissionLabel("应用管理")]
                public const string Menu = "app";

                [PermissionLabel("新增应用")]
                public const string Add = "app:add";

                // 没标特性，名字要回退成字段名
                public const string Unlabeled = "app:unlabeled";
            }

            public static class Plain
            {
                public const string Item = "plain";
            }

            /// <summary>非静态的嵌套类同样是分组。</summary>
            public class NonStatic
            {
                public const string Only = "nonStatic";
                public const string OnlyAction = "nonStatic:do";
            }
        }

        public static class DuplicateLeft
        {
            public const string X = "dup:x";
        }

        public static class DuplicateRight
        {
            public const string Y = "dup:x";
        }

        /// <summary>不是常量、也不是 string 的成员都不该进树。</summary>
        public static class NotPermissions
        {
            public static readonly string Field = "should-not-appear";
            public const int Number = 1;
            public const string Empty = "";
        }

        #endregion

        [Fact]
        public void 嵌套类是分组_常量是叶子()
        {
            var tree = PermissionCatalog.Build(typeof(Samples));

            // 根常量 1 个 + 3 个分组（根上的常量排在最前）
            Assert.Equal(4, tree.Count);
            Assert.Equal("root", tree[0].Code);
            Assert.Equal(EmPermissionKind.Module, tree[0].Kind);

            Assert.Null(tree[1].Code);
            Assert.Equal(EmPermissionKind.Group, tree[1].Kind);
            Assert.Equal("应用", tree[1].Name);
            Assert.Equal(3, tree[1].Children.Count);
        }

        [Fact]
        public void 编码带冒号是动作_不带冒号是模块()
        {
            var app = PermissionCatalog.Build(typeof(Samples)).Single(x => x.Name == "应用");

            Assert.Equal(EmPermissionKind.Module, app.Children[0].Kind);  // app
            Assert.Equal(EmPermissionKind.Action, app.Children[1].Kind);  // app:add
        }

        [Fact]
        public void 顺序按源码声明()
        {
            var app = PermissionCatalog.Build(typeof(Samples)).Single(x => x.Name == "应用");

            Assert.Equal(["app", "app:add", "app:unlabeled"], app.Children.Select(x => x.Code!).ToArray());
        }

        [Fact]
        public void 没标特性时回退成标识符()
        {
            var tree = PermissionCatalog.Build(typeof(Samples));

            var plain = tree.Single(x => x.Name == "Plain");
            Assert.Equal("Item", plain.Children[0].Name);
            Assert.Equal("plain", plain.Children[0].Code);
        }

        [Fact]
        public void 非静态嵌套类也算分组()
        {
            var node = PermissionCatalog.Build(typeof(Samples)).Single(x => x.Name == "NonStatic");

            Assert.Equal(EmPermissionKind.Group, node.Kind);
            Assert.Equal(2, node.Children.Count);
        }

        [Fact]
        public void 非常量与空编码不进树()
        {
            var tree = PermissionCatalog.Build(typeof(NotPermissions));

            Assert.Empty(tree);
        }

        [Fact]
        public void 多个根按传入顺序拼接()
        {
            var tree = PermissionCatalog.Build(typeof(DuplicateLeft), typeof(Samples));

            Assert.Equal("dup:x", tree[0].Code);
            Assert.Equal("root", tree[1].Code);
        }

        [Fact]
        public void 编码重复直接抛()
        {
            var ex = Assert.Throws<InvalidOperationException>(
                () => PermissionCatalog.Build(typeof(DuplicateLeft), typeof(DuplicateRight)));

            Assert.Contains("dup:x", ex.Message);
        }

        [Fact]
        public void Flatten只留带编码的叶子()
        {
            var flat = PermissionCatalog.Flatten(PermissionCatalog.Build(typeof(Samples)));

            Assert.Equal(7, flat.Count);
            Assert.All(flat, x => Assert.NotNull(x.Code));
            Assert.DoesNotContain(flat, x => x.Kind == EmPermissionKind.Group);
        }
    }
}
