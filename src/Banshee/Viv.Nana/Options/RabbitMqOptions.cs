namespace Viv.Nana.Options
{
    /// <summary>
    /// RabbitMQ 连接配置（<see cref="NanaOptions.Provider"/> = RabbitMQ 时生效）。
    /// </summary>
    public class RabbitMqOptions
    {
        /// <summary>RabbitMQ 主机地址</summary>
        public string Host { get; set; } = "localhost";

        /// <summary>RabbitMQ 端口</summary>
        public int Port { get; set; } = 5672;

        /// <summary>RabbitMQ 用户名</summary>
        public string UserName { get; set; } = "guest";

        /// <summary>RabbitMQ 密码</summary>
        public string Password { get; set; } = "guest";

        /// <summary>RabbitMQ 虚拟主机</summary>
        public string VirtualHost { get; set; } = "/";

        /// <summary>
        /// 拼 AMQP URI。Wolverine 的 <c>UseRabbitMq(Uri)</c> 与健康检查共用这一处规则：
        /// 用户名/密码要转义（密码里带 @ 或 : 是常见配置），vhost 去掉前导斜杠。
        /// 两边规则一旦不一致，会出现「Wolverine 连得上、健康检查连不上」的假红。
        /// </summary>
        internal Uri BuildUri()
        {
            var vhost = VirtualHost.TrimStart('/');
            return new Uri(
                $"amqp://{Uri.EscapeDataString(UserName)}:{Uri.EscapeDataString(Password)}@{Host}:{Port}/{vhost}");
        }
    }
}
