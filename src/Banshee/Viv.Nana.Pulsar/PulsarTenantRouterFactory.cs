using System.Reflection;
using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// 按 <see cref="PulsarOptions.TenantRouter"/> 创建租户路由实例：
    /// 未配置 → <see cref="DefaultPulsarTenantRouter"/>；配置了 → 解析类型并要求实现 <see cref="IPulsarTenantRouter"/>。
    /// 找不到类型 / 未实现接口 / 无可用构造 → 启动期抛，不静默回退到默认路由。
    /// </summary>
    internal static class PulsarTenantRouterFactory
    {
        public static IPulsarTenantRouter Create(NanaOptions options)
        {
            var typeName = options.Pulsar?.TenantRouter;
            if (string.IsNullOrWhiteSpace(typeName))
                return new DefaultPulsarTenantRouter(options);

            var name = typeName.Trim();
            var type = ResolveType(name);
            if (type is null)
                throw new InvalidOperationException(
                    $"Pulsar.TenantRouter 指定的类型找不到：「{name}」。请写实现 {nameof(IPulsarTenantRouter)} 的完整类型名（建议程序集限定名）");

            if (!typeof(IPulsarTenantRouter).IsAssignableFrom(type))
                throw new InvalidOperationException(
                    $"Pulsar.TenantRouter 指定的类型 {type.FullName} 未实现 {nameof(IPulsarTenantRouter)}");

            try
            {
                // 优先 (NanaOptions) 构造，其次无参构造
                if (type.GetConstructor([typeof(NanaOptions)]) is { } withOptions)
                    return (IPulsarTenantRouter)withOptions.Invoke([options]);

                if (type.GetConstructor(Type.EmptyTypes) is not null)
                    return (IPulsarTenantRouter)Activator.CreateInstance(type)!;
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                throw ex.InnerException;
            }

            throw new InvalidOperationException(
                $"Pulsar.TenantRouter 类型 {type.FullName} 缺少可用构造函数：需要 (NanaOptions) 或无参构造");
        }

        private static Type? ResolveType(string name)
        {
            // 程序集限定名优先；短名/全名在已加载程序集里找（RegisterNana 已 ForceLoadReferencedAssemblies）
            var direct = Type.GetType(name, throwOnError: false);
            if (direct is not null) return direct;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t is not null).ToArray()!; }

                var match = types.FirstOrDefault(t => t.FullName == name || t.Name == name);
                if (match is not null) return match;
            }

            return null;
        }
    }
}
