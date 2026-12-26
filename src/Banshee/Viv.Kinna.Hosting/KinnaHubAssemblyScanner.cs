using System.Reflection;
using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.SignalR;

namespace Viv.Kinna.Hosting
{
    /// <summary>
    /// 在指定程序集里找「自闭合」的 Kinna Hub：具体类，且基类链上有 <c>KinnaHubBase&lt;Self&gt;</c>。
    ///
    /// 普通 SignalR Hub（只继承 <see cref="Hub"/>）、抽象基类、开放泛型定义都不会被装配：
    /// 它们要么不是长连接入口，要么没有自己的身份与准入语义，自动装配只会制造静默放行。
    /// </summary>
    internal static class KinnaHubAssemblyScanner
    {
        public static IReadOnlyList<Type> FindHubs(IReadOnlyList<Assembly> assemblies)
        {
            var found = new List<Type>();
            foreach (var assembly in assemblies)
            {
                foreach (var type in GetTypes(assembly))
                {
                    if (type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
                        && IsSelfClosingHub(type))
                    {
                        found.Add(type);
                    }
                }
            }

            return found.Distinct()
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// 扫到的程序集里继承 <see cref="Hub"/> 但没有 <c>KinnaHubBase&lt;Self&gt;</c> 的具体类。
        /// 它们不会被自动装配，只作为启动告警（可能是与本框架无关的普通 SignalR Hub）。
        /// </summary>
        public static IReadOnlyList<Type> FindUnsupportedHubs(
            IReadOnlyList<Assembly> assemblies,
            IReadOnlyCollection<Type> registered)
        {
            var registeredSet = new HashSet<Type>(registered);
            var found = new List<Type>();
            foreach (var assembly in assemblies)
            {
                foreach (var type in GetTypes(assembly))
                {
                    if (type is not { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false, ContainsGenericParameters: false })
                    {
                        continue;
                    }

                    if (!typeof(Hub).IsAssignableFrom(type) || registeredSet.Contains(type))
                    {
                        continue;
                    }

                    found.Add(type);
                }
            }

            return found.Distinct()
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();
        }

        private static bool IsSelfClosingHub(Type type)
        {
            for (var current = type.BaseType; current is not null; current = current.BaseType)
            {
                if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(KinnaHubBase<>))
                {
                    return current.GetGenericArguments()[0] == type;
                }
            }

            return false;
        }

        private static Type[] GetTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // 个别类型加载不了时用拿得到的那些继续扫；漏一个 Hub 会在「没有找到」或启动告警里体现
                return ex.Types.Where(type => type is not null).ToArray()!;
            }
        }
    }
}
