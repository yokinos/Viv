using System.Reflection;

namespace Viv.Nana.Abstractions
{
    /// <summary>
    /// 传输无关的拓扑命名部件：事件基名、服务名、实例标识。
    /// 具体地址（队列 / 交换机 / topic / 订阅）由各传输子模块拿这些部件自己拼，
    /// 这里不出现任何单一 MQ 的词汇。发布方与消费方共用同一份规则，任何一处漂移都会导致消息收不到。
    /// </summary>
    public static class NanaNaming
    {
        /// <summary>
        /// 去 Event 后缀（大小写不敏感）：TestApexEvent → TestApex，PlainMessage → PlainMessage
        /// </summary>
        public static string GetEventBaseName(Type messageType)
        {
            var name = messageType.Name;
            if (name.EndsWith("Event", StringComparison.OrdinalIgnoreCase))
                name = name[..^5];
            return name;
        }

        /// <summary>
        /// 消费服务名（入口程序集名）。队列/订阅后缀与消费锁 Key 共用，保证 fanout 下各服务各持一把锁。
        /// </summary>
        public static string CurrentServiceName { get; } =
            Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName ?? "app";

        private static string? _instanceIdOverride;

        private static string? _instanceId;

        /// <summary>设置实例标识覆盖值（由 <c>AddVivWolverine</c> 从 <c>NanaOptions.InstanceId</c> 灌入；null = 回到环境推导）</summary>
        public static void SetInstanceId(string? instanceId)
        {
            _instanceIdOverride = instanceId;
            _instanceId = null;
        }

        /// <summary>
        /// 实例标识，广播队列/订阅名的最后一段。
        /// 优先级：显式配置 → POD_NAME → HOSTNAME → {MachineName}-{ProcessId}。
        /// 不能用 EnvOption.MachineId：那是配置里的常量，多副本会撞成同一个队列名。
        /// </summary>
        public static string InstanceId
        {
            get
            {
                if (_instanceId is not null) return _instanceId;

                var resolved = NormalizeInstanceId(
                    _instanceIdOverride
                    ?? NonEmptyOrNull(Environment.GetEnvironmentVariable("POD_NAME"))
                    ?? NonEmptyOrNull(Environment.GetEnvironmentVariable("HOSTNAME"))
                    ?? $"{Environment.MachineName}-{Environment.ProcessId}");

                _instanceId = resolved;
                return resolved;
            }
        }

        private static string? NonEmptyOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>
        /// 实例标识净化：只允许 ASCII 字母数字与 <c>. _ -</c>，截到 64 字节（主机名可能带 Unicode，队列名有长度约束）。
        /// </summary>
        public static string NormalizeInstanceId(string raw)
        {
            var chars = new char[raw.Length];
            for (var i = 0; i < raw.Length; i++)
            {
                var ch = raw[i];
                var keep = (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z')
                        || (ch >= '0' && ch <= '9') || ch is '.' or '_' or '-';
                chars[i] = keep ? ch : '-';
            }

            var name = new string(chars).Trim('-', '.');
            if (name.Length == 0) name = "instance";
            return name.Length <= 64 ? name : name[..64];
        }
    }
}
