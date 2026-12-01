using System.Collections.Concurrent;
using System.Reflection;
using Viv.Elysia.Attributes;

namespace Viv.Elysia.Permission
{
    /// <summary>
    /// 把「用常量类声明的权限编码」反射成一棵树，供后台配置权限点时选择编码，
    /// 免得手打 <c>app:add</c> 这种字符串拼错 —— 拼错不会编译报错，只会在运行期表现成没权限。
    ///
    /// <para><b>怎么组织的</b>：<c>public const string</c> 字段 = 叶子（权限编码），
    /// 嵌套类 = 分组（只为归类，不带编码）。所以下面这种声明就读成两层：</para>
    ///
    /// <code>
    /// public class Permissions                     // 根，不出现
    /// {
    ///     [PermissionLabel("应用")] public class App // 分组
    ///     {
    ///         [PermissionLabel("新增应用")] public const string Add = "app:add";  // 动作
    ///         [PermissionLabel("应用管理")] public const string Menu = "app";     // 模块
    ///     }
    /// }
    /// </code>
    ///
    /// <para><b>为什么在框架层而不在业务层</b>：这里只认「常量的形状」，不认识任何具体编码 ——
    /// 哪些编码该存在是每个应用自己的事。调用方把自己的常量类 <c>typeof</c> 传进来即可。</para>
    ///
    /// <para><b>结果会被缓存</b>：常量是编译期固定的，反射一次就够。所以返回的节点是<b>共享实例</b>，
    /// 调用方可以读、不要改（改 <c>Children</c> 会污染后续所有调用）。</para>
    /// </summary>
    public static class PermissionCatalog
    {
        private static readonly ConcurrentDictionary<Type, IReadOnlyList<PermissionCatalogNode>> Cache = new();

        /// <summary>
        /// 反射出权限树。可传多个根类型，按传入顺序拼接。
        /// </summary>
        /// <param name="roots">声明权限常量的类型，通常就是那个 <c>Permissions</c> 类。</param>
        /// <exception cref="InvalidOperationException">同一个编码被声明了两次。</exception>
        public static IReadOnlyList<PermissionCatalogNode> Build(params Type[] roots)
        {
            ArgumentNullException.ThrowIfNull(roots);

            if (roots.Length == 0)
            {
                return [];
            }

            var nodes = new List<PermissionCatalogNode>();
            foreach (var root in roots)
            {
                ArgumentNullException.ThrowIfNull(root);
                nodes.AddRange(Cache.GetOrAdd(root, BuildRoot));
            }

            // 只在首次反射时查重就够了，但多个 root 之间也要查 —— 成本是几十次字典写入，不值得为它加缓存分支
            EnsureNoDuplicateCode(nodes);
            return nodes;
        }

        /// <summary>
        /// 把树拍平成编码清单（只留带编码的叶子）。适合做「这个编码是否存在」的校验。
        /// </summary>
        public static IReadOnlyList<PermissionCatalogNode> Flatten(IEnumerable<PermissionCatalogNode> nodes)
        {
            ArgumentNullException.ThrowIfNull(nodes);

            var result = new List<PermissionCatalogNode>();
            Walk(nodes);
            return result;

            void Walk(IEnumerable<PermissionCatalogNode> current)
            {
                foreach (var node in current)
                {
                    if (node.Code is not null)
                    {
                        result.Add(node);
                    }

                    Walk(node.Children);
                }
            }
        }

        /// <summary>
        /// 根类型自己可能直接挂常量（不分组的扁平写法），也可能只有嵌套分组，两种都收。
        /// </summary>
        private static IReadOnlyList<PermissionCatalogNode> BuildRoot(Type type)
        {
            var nodes = new List<PermissionCatalogNode>(BuildLeaves(type));
            nodes.AddRange(GroupTypes(type).Select(BuildGroup));
            return nodes;
        }

        private static PermissionCatalogNode BuildGroup(Type type)
        {
            var node = new PermissionCatalogNode
            {
                Name = Label(type) ?? type.Name,
                Kind = EmPermissionKind.Group
            };

            node.Children.AddRange(BuildLeaves(type));
            node.Children.AddRange(GroupTypes(type).Select(BuildGroup));
            return node;
        }

        /// <summary>
        /// 嵌套的公开类就是分组。注意 <c>static class</c> 编译出来是 <c>abstract sealed</c>，
        /// 不能拿 <c>IsAbstract</c> 当过滤条件，否则权限类（几乎都是静态的）会被整个跳过。
        /// </summary>
        private static IEnumerable<Type> GroupTypes(Type type)
            => type.GetNestedTypes(BindingFlags.Public)
                .Where(static t => t.IsClass && !t.Name.Contains('<'))
                .OrderBy(static t => t.MetadataToken);

        /// <summary>
        /// <c>public const string</c> 才是权限编码。按 <see cref="MemberInfo.MetadataToken"/> 排序，
        /// 保持源码里的书写顺序 —— <c>GetFields</c> 的返回顺序不保证与声明一致。
        /// </summary>
        private static IEnumerable<PermissionCatalogNode> BuildLeaves(Type type)
            => type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(static f => f is { IsLiteral: true, IsInitOnly: false } && f.FieldType == typeof(string))
                .OrderBy(static f => f.MetadataToken)
                .Select(static f =>
                {
                    var code = f.GetRawConstantValue() as string;
                    if (string.IsNullOrWhiteSpace(code))
                    {
                        return null;
                    }

                    return new PermissionCatalogNode
                    {
                        Code = code,
                        Name = Label(f) ?? f.Name,
                        Kind = code.Contains(':') ? EmPermissionKind.Action : EmPermissionKind.Module
                    };
                })
                .OfType<PermissionCatalogNode>();

        private static string? Label(MemberInfo member)
            => member.GetCustomAttribute<PermissionLabelAttribute>(inherit: false)?.Name;

        private static void EnsureNoDuplicateCode(IReadOnlyList<PermissionCatalogNode> roots)
        {
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            Walk(roots, parent: null);

            void Walk(IEnumerable<PermissionCatalogNode> nodes, string? parent)
            {
                foreach (var node in nodes)
                {
                    var path = parent is null ? node.Name : $"{parent} / {node.Name}";

                    if (node.Code is { } code && !seen.TryAdd(code, path))
                    {
                        throw new InvalidOperationException(
                            $"权限编码重复：{code}（{seen[code]} 与 {path}）。同一应用内编码必须唯一，" +
                            "否则编码→位号的映射会互相覆盖。");
                    }

                    Walk(node.Children, path);
                }
            }
        }
    }
}
