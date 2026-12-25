namespace Viv.Nana.Abstractions.Options
{
    /// <summary>
    /// RabbitMQ 连接配置（<see cref="NanaOptions.Provider"/> = RabbitMQ 时生效）。
    /// 纯配置契约；AMQP URI 的拼法等连接行为留在 <c>Viv.Nana.RabbitMq</c>（<c>RabbitMqOptionsExtensions.BuildUri</c>），
    /// 由 Wolverine 接线与健康检查共用同一处。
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
    }
}
