using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.EntityFrameworkCore;
using Viv.Momo.Dialect;
using Viv.Momo.Enums;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Momo
{
    /// <summary>
    /// 方言与 EF provider 登记处。父模块不引用 SqlServer / PostgreSQL 子模块，
    /// 子模块加载时登记；未登记时按程序集名尝试加载。
    ///
    /// <see cref="Assembly.Load(string)"/> 只认调用方（本程序集）的 deps，父模块没引用子模块时会 FileNotFound。
    /// 所以简单名失败后再按输出目录路径加载，并主动跑模块构造，测试与宿主只要把子模块 DLL 拷到旁边就能工作。
    /// </summary>
    public static class MomoProviderCatalog
    {
        private static readonly Dictionary<DatabaseSourceType, ISqlDialect> Dialects = new();
        private static readonly Dictionary<DatabaseSourceType, Action<DbContextOptionsBuilder, string, QueryTrackingBehavior>> EfConfigurators = new();

        public static void RegisterDialect(DatabaseSourceType source, ISqlDialect dialect)
            => Dialects[source] = dialect;

        public static void RegisterEf(DatabaseSourceType source, Action<DbContextOptionsBuilder, string, QueryTrackingBehavior> configure)
            => EfConfigurators[source] = configure;

        public static ISqlDialect Dialect(DatabaseSourceType source)
        {
            EnsureLoaded();
            if (!Dialects.TryGetValue(source, out var dialect))
                throw new ArgumentOutOfRangeException(nameof(source), source, "未支持的数据库类型");
            return dialect;
        }

        public static void ConfigureEf(DbContextOptionsBuilder optionsBuilder, DatabaseSourceType source, string connectionString, QueryTrackingBehavior tracking)
        {
            EnsureLoaded();
            if (!EfConfigurators.TryGetValue(source, out var configure))
                throw new NotSupportedException($"不支持的数据库类型：{source}");
            configure(optionsBuilder, connectionString, tracking);
        }

        private static void EnsureLoaded()      
        {
            TryLoad("Viv.Momo.SqlServer");
            TryLoad("Viv.Momo.PostgreSQL");
        }

        private static void TryLoad(string assemblyName)
        {
            var assembly = FindLoaded(assemblyName) ?? LoadAssembly(assemblyName);
            if (assembly is null) return;

            // LoadFrom 只把程序集装进来，<Module> 的初始化器要等第一次用到该模块的类型才跑。
            // 目录登记写在 ModuleInitializer 里，所以加载后必须主动跑一次模块构造。
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        }

        private static Assembly? FindLoaded(string assemblyName)
            => AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => string.Equals(assembly.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase));

        private static Assembly? LoadAssembly(string assemblyName)
        {
            try
            {
                return Assembly.Load(assemblyName);
            }
            catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
            }

            foreach (var directory in ProbeDirectories())
            {
                var path = Path.Combine(directory, assemblyName + ".dll");
                if (!File.Exists(path)) continue;

                try
                {
                    return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
                }
                catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                }
            }

            return null;
        }

        private static IEnumerable<string> ProbeDirectories()
        {
            yield return AppContext.BaseDirectory;

            var location = typeof(MomoProviderCatalog).Assembly.Location;
            if (string.IsNullOrEmpty(location)) yield break;

            var directory = Path.GetDirectoryName(location);
            if (!string.IsNullOrEmpty(directory)
                && !string.Equals(directory, AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            {
                yield return directory;
            }
        }
    }
}
