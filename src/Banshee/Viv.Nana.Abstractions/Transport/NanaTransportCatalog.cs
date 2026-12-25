using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Abstractions.Transport
{
    /// <summary>
    /// 传输适配器登记处。父模块不引用子模块，子模块在加载时把工厂登记进来；
    /// 未登记时按程序集名尝试加载，保证测试与宿主只要把子模块 DLL 拷到输出目录就能工作。
    ///
    /// <see cref="Assembly.Load(string)"/> 只认调用方（本程序集）的 deps，父模块没引用子模块时会 FileNotFound。
    /// 所以简单名失败后再按输出目录路径加载。
    /// </summary>
    public static class NanaTransportCatalog
    {
        private static readonly Dictionary<MqProvider, Func<INanaTransport>> Factories = new();

        public static void Register(MqProvider provider, Func<INanaTransport> factory)
        {
            Factories[provider] = factory;
        }

        public static INanaTransport Create(NanaOptions options)
        {
            EnsureLoaded(options.Provider);
            if (!Factories.TryGetValue(options.Provider, out var factory))
            {
                throw new NotSupportedException($"不支持的 MQ 传输：{options.Provider}");
            }

            return factory();
        }

        private static void EnsureLoaded(MqProvider provider)
        {
            if (Factories.ContainsKey(provider)) return;

            var assemblyName = provider switch
            {
                MqProvider.RabbitMq => "Viv.Nana.RabbitMq",
                MqProvider.Pulsar => "Viv.Nana.Pulsar",
                _ => null
            };

            if (assemblyName is null) return;

            TryLoad(assemblyName);
        }

        private static void TryLoad(string assemblyName)
        {
            var assembly = FindLoaded(assemblyName) ?? LoadAssembly(assemblyName);
            if (assembly is null) return;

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

            var location = typeof(NanaTransportCatalog).Assembly.Location;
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
