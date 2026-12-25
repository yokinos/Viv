using System;
using System.Collections.Generic;
using System.Text;
using Viv.Clockwork.Options;
using Viv.Contracts.Abstractions.Enums;
using Viv.Delusion.Magic;
using Viv.Keke;
using Viv.Kinna.Options;
using Viv.Log;
using Viv.Momo.Options;
using Viv.Redis;
using Viv.Engine.Abstractions;
using Viv.Nana.Mqtt;
using Viv.Contracts.Abstractions.Options;
using Viv.Skirk.Inbox.Options;
using Viv.Skirk.Outbox.Options;
using Viv.Skirk.AsyncTask.Options;
using Viv.Nana.Abstractions.Options;

#nullable disable
namespace Viv.Engine.Options
{
    public class VivOptions
    {
        public VivOptions() { }

        /// <summary>
        /// 环境
        /// </summary>
        public EnvOptions EnvOption { get; set; }

        /// <summary>
        /// 当前程序的DI设置：自动注册的扫描规则集合（服务 / 仓储等实现类按同一套规则并集扫描）
        /// </summary>
        public List<FilterTypeOptions> DIOptions { get; set; }

        /// <summary>
        /// 缓存设置
        /// </summary>
        public VivCacheOptions CacheOption { get; set; }

        /// <summary>
        /// 日志设置
        /// </summary>
        public LogOptions LogOption { get; set; }

        /// <summary>
        /// 数据库设置
        /// </summary>
        public DatabaseOptions DatabaseOption { get; set; }

        /// <summary>
        /// MQ设置
        /// </summary>
        public NanaOptions NanaOption { get; set; }

        /// <summary>
        /// 发件箱（事务性消息投递）。为 null = 不启用。
        /// </summary>
        public OutboxOptions OutboxOption { get; set; }

        /// <summary>
        /// Inbox 清理（已接受行的保留期）。为 null 时取默认值 —— Inbox 的启用只要求配了 DatabaseOption。
        /// </summary>
        public InboxOptions InboxOption { get; set; }

        /// <summary>
        /// MQTT 接入（设备）。为 null = 不启用。
        /// </summary>
        public MqttOptions MqttOption { get; set; }

        /// <summary>
        /// 令牌设置
        /// </summary>
        public TokenOptions TokenOption { get; set; }

        /// <summary>
        /// 定时任务配置
        /// </summary>
        public TickOptions TickOption { get; set; }

        /// <summary>
        /// 跨服务通信配置（HTTP + gRPC）
        /// </summary>
        public KekeOptions KekeOption { get; set; }

        /// <summary>
        /// CORS 允许的 Origin。未配置时 Development 允许本机回环，其他环境不允许跨域。
        /// </summary>
        public CorsOptions CorsOption { get; set; }

        /// <summary>
        /// S3 配置（用于存储和检索文件）
        /// </summary>
        public S3Options S3Option { get; set; }

        /// <summary>
        /// 异步任务（Viv.Skirk）。为 null = 不启用；Api 与 Worker 共享任务表，谁执行看 EnableWorker
        /// </summary>
        public SkirkOption SkirkOption { get; set; }

        /// <summary>
        /// 长连接（Viv.Kinna）。模块开关 + 各 Hub 配置清单（<c>Hubs</c> 数组，每项用 <c>HubName</c>
        /// 对应 <c>AddKinna&lt;THub&gt;()</c>）；为 null = 不启用
        /// </summary>
        public KinnaModuleOptions KinnaOption { get; set; }
    }
}
