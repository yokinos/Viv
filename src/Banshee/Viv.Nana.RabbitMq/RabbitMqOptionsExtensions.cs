using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.RabbitMq
{
    /// <summary>
    /// RabbitMQ 连接行为：AMQP URI 拼法。
    /// Wolverine 的 <c>UseRabbitMq(Uri)</c> 与健康检查共用这一处规则：
    /// 用户名/密码要转义（密码里带 @ 或 : 是常见配置），vhost 去掉前导斜杠。
    /// 两边规则一旦不一致，会出现「Wolverine 连得上、健康检查连不上」的假红。
    /// </summary>
    internal static class RabbitMqOptionsExtensions
    {
        internal static Uri BuildUri(this RabbitMqOptions options)
        {
            var vhost = options.VirtualHost.TrimStart('/');
            return new Uri(
                $"amqp://{Uri.EscapeDataString(options.UserName)}:{Uri.EscapeDataString(options.Password)}@{options.Host}:{options.Port}/{vhost}");
        }
    }
}
