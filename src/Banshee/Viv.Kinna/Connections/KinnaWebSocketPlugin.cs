using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace Viv.Kinna.Connections
{
    /// <summary>
    /// 原生 WebSocket 插件。父模块不引用 WebSockets 子模块，子模块加载时把实现登记进来。
    /// </summary>
    public interface IKinnaWebSocketPlugin
    {
        void AddServices<THub>(IServiceCollection services) where THub : Hub;

        IKinnaClientSender CreateSender<THub>(IServiceProvider services, IKinnaClientSender signalr, bool enableSignalR)
            where THub : Hub;
    }

    public static class KinnaWebSocketPlugin
    {
        public static IKinnaWebSocketPlugin? Current { get; set; }

        public static void EnsureLoaded()
        {
            if (Current is not null) return;

            TryLoad("Viv.Kinna.WebSockets");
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

            var location = typeof(KinnaWebSocketPlugin).Assembly.Location;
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
