using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System;
using System.Linq;
using System.Threading.Tasks;
using Viv.Delusion.Extension;
using Viv.Log;

namespace Viv.Redis
{
    /// <summary>
    /// RESP 兼容服务端的连接提供者（DI 单例）。
    ///
    /// 进程内一条 <see cref="IConnectionMultiplexer"/>，首次取用时才按 <see cref="RedisOptions.RedisMode"/> 建连；
    /// 连接生命周期跟随进程，不随任何实例释放（原 <c>RedisFactory</c> 的静态状态收在这里）。
    /// </summary>
    public sealed class RedisConnectionProvider
    {
        private readonly RedisOptions _options;
        private readonly ILoggerContract _logger;
        private readonly Lazy<Task<IConnectionMultiplexer>> _connection;

        public RedisConnectionProvider(ILoggerContract logger, IOptions<RedisOptions> options)
        {
            ArgumentNullException.ThrowIfNull(logger);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(options.Value);

            _options = options.Value;
            ValidateOptionsByMode(_options);
            _logger = logger;
            _connection = new Lazy<Task<IConnectionMultiplexer>>(ConnectAsync, LazyThreadSafetyMode.ExecutionAndPublication);
        }

        /// <summary>取进程级连接（懒建；失败也按 Lazy 语义缓存，连接异常由调用方抛出）。</summary>
        internal Task<IConnectionMultiplexer> GetConnectionAsync() => _connection.Value;

        private async Task<IConnectionMultiplexer> ConnectAsync()
        {
            var config = _options.RedisMode switch
            {
                RedisMode.Standalone => BuildConfig(_options),
                RedisMode.Cluster => BuildConfig(_options),
                RedisMode.Sentinel => BuildSentinelConfig(_options),
                _ => throw new NotSupportedException($"不支持的Redis部署模式: {_options.RedisMode}"),
            };

            var connection = await ConnectionMultiplexer.ConnectAsync(config).ConfigureAwait(false);
            RegisterConnectionEvents(connection);
            return connection;
        }

        private static ConfigurationOptions BuildConfig(RedisOptions options)
        {
            var config = ConfigurationOptions.Parse(options.ConnectionString);
            SetCommonConfig(config, options);
            return config;
        }

        private static ConfigurationOptions BuildSentinelConfig(RedisOptions options)
        {
            var config = new ConfigurationOptions
            {
                CommandMap = CommandMap.Sentinel,
                TieBreaker = "",
                ServiceName = options.SentinelMasterName
            };

            SetCommonConfig(config, options);
            foreach (var endPoint in options.SentinelEndPoints ?? Enumerable.Empty<string>())
            {
                var parts = endPoint.Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[1], out int port))
                {
                    throw new ArgumentException($"哨兵节点格式错误: {endPoint}，正确格式：ip:port（如 127.0.0.1:26379）");
                }
                config.EndPoints.Add(parts[0], port);
            }

            return config;
        }

        private static void SetCommonConfig(ConfigurationOptions config, RedisOptions options)
        {
            config.ConnectTimeout = options.ConnectTimeout;
            config.SyncTimeout = options.SyncTimeout;
            config.AllowAdmin = options.AllowAdmin;
            config.AbortOnConnectFail = options.AbortOnConnectFail;
            config.DefaultDatabase = options.DefaultDatabase;
            if (!string.IsNullOrWhiteSpace(options.Password))
            {
                config.Password = options.Password;
            }
            config.KeepAlive = options.KeepAlive;
        }

        private static void ValidateOptionsByMode(RedisOptions options)
        {
            switch (options.RedisMode)
            {
                case RedisMode.Standalone:
                case RedisMode.Cluster:
                    if (options.ConnectionString.IsNullOrEmpty())
                    {
                        throw new Exception($"{options.RedisMode}模式下必须配置有效的连接字符串");
                    }
                    break;

                case RedisMode.Sentinel:
                    if (options.SentinelEndPoints.IsNullOrEmpty())
                    {
                        throw new Exception("哨兵模式下必须配置至少一个哨兵节点");
                    }
                    if (options.SentinelMasterName.IsNullOrEmpty())
                    {
                        throw new Exception("哨兵模式下必须配置主节点名称");
                    }
                    break;

                default:
                    throw new NotSupportedException($"不支持的Redis模式: {options.RedisMode}");
            }
        }

        /// <summary>
        /// 注册连接事件：连接失败 / 恢复 / 错误消息 / 配置变更 / 哈希槽移动 / 内部错误。
        /// </summary>
        private void RegisterConnectionEvents(IConnectionMultiplexer connection)
        {
            connection.ConnectionFailed += (sender, args) =>
            {
                WriteLog($"Redis连接失败: {args.Exception?.Message}, Endpoint: {args.EndPoint}, FailureType: {args.FailureType}");
                RedisMetrics.RecordConnectionFailed(args.EndPoint?.ToString() ?? "unknown");
            };
            connection.ConnectionRestored += (sender, args) =>
            {
                WriteLog($"Redis连接已恢复, Endpoint: {args.EndPoint}, FailureType: {args.FailureType}");
                RedisMetrics.RecordConnectionRestored(args.EndPoint?.ToString() ?? "unknown");
            };
            connection.ErrorMessage += (sender, args) =>
            {
                WriteLog($"Redis错误消息: {args.Message}");
            };
            connection.ConfigurationChanged += (sender, args) =>
            {
                WriteLog("Redis配置已更改");
            };
            connection.HashSlotMoved += (sender, args) =>
            {
                WriteLog($"Redis哈希槽已移动: NewEndPoint: {args.NewEndPoint}, OldEndPoint: {args.OldEndPoint}");
            };
            connection.InternalError += (sender, args) =>
            {
                WriteLog($"Redis内部错误: {args.Exception?.Message}", args.Exception);
            };
        }

        private void WriteLog(string message, Exception? ex = null)
        {
            if (ex == null)
            {
                _logger?.Error(message);
            }
            else
            {
                _logger?.Error(message, ex);
            }
        }
    }
}
