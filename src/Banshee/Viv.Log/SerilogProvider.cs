using Serilog;
using Viv.Delusion;

namespace Viv.Log
{
    public static class SerilogProvider
    {
        private static bool _initialized;
        private static readonly Lock _lock = new();

        /// <summary>
        /// 统一输出模板。<c>{TraceId}</c> 读的是 <c>LogContext</c> 里的属性（请求入口、
        /// <see cref="VivTraceScope"/> 都会推），没有时渲染成空 —— 不配这一项的话默认模板
        /// 不渲染属性，本地 console / file 永远看不到 traceId，只有 Seq 里有。
        /// </summary>
        private const string OutputTemplate =
            "[{Timestamp:HH:mm:ss} {Level:u3}] [{TraceId}] {Message:lj}{NewLine}{Exception}";

        public static void Initialize(LogOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (_initialized) return;

            lock (_lock)
            {
                if (_initialized) return;

                try
                {
                    var config = new LoggerConfiguration()
                        .MinimumLevel.Is(options.MinimumLevel)
                        .Enrich.FromLogContext();

                    if (options.IsUseConsole) config.WriteTo.Console(outputTemplate: OutputTemplate);
                    if (options.IsUseFile) config.WriteTo.File(options.LogFilePath, rollingInterval: RollingInterval.Day, outputTemplate: OutputTemplate);

                    if (options.IsUseSeq)
                    {
                        config.WriteTo.Seq(
                            serverUrl: options.SeqUrl ?? "http://localhost:5341",
                            apiKey: string.IsNullOrEmpty(options.SeqApiKey) ? null : options.SeqApiKey);
                    }

                    Serilog.Log.Logger = config.CreateLogger();
                }
                catch (Exception ex)
                {
                    Serilog.Debugging.SelfLog.WriteLine($"日志初始化失败: {ex}");
                    Serilog.Log.Logger = new LoggerConfiguration()
                        .MinimumLevel.Is(options.MinimumLevel)
                        .WriteTo.Console(outputTemplate: OutputTemplate)
                        .CreateLogger();
                }

                _initialized = true;
            }
        }

        public static ILogger GetLogger() => Serilog.Log.Logger;

        /// <summary>
        /// Serilog 全局 logger 是否已经建起来。
        ///
        /// 给装配期摘要用：没初始化时 <see cref="Serilog.Log.Logger"/> 是 SilentLogger，
        /// 写进去等于丢掉，调用方据此决定要不要退回控制台。
        /// </summary>
        public static bool IsInitialized => _initialized;

        public static void CloseAndFlush()
        {
            if (_initialized)
                Serilog.Log.CloseAndFlush();
        }
    }
}
