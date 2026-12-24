using System;
using System.Collections.Generic;

namespace Viv.Engine.Gateway.Options
{
    /// <summary>网关自身配置（对应 appsettings.json 的 VivGateway 节点）</summary>
    public class VivGatewayOptions
    {
        public const string SectionName = "VivGateway";

        /// <summary>
        /// 服务名 → 网关短名。配了就用配置，没配才按服务名推断。
        /// 例：{ "viv-herta-link": "hertalink" } → /hertalink/api/...
        /// </summary>
        public Dictionary<string, string> ShortNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 下游请求的活动超时（秒），主要给 SSE / 长回答用，默认 1800。
        /// YARP 默认 100 秒，长流会被掐断；调小可以更快回收卡死的下游连接。
        /// 配 &lt;= 0 用默认值。
        ///
        /// <para>
        /// 注意：YARP 的 ActivityTimeout 挂在 **cluster** 上，无法按路由区分是否流式。
        /// 所以这个值对同一服务的 api / docs / ws 全部生效，普通 API 也会吃 30 分钟
        /// （代价是悬挂的下游连接最长占这么久，而不是 YARP 默认的 100 秒）。
        /// </para>
        /// </summary>
        public int StreamActivityTimeoutSeconds { get; set; } = 1800;

        /// <summary>
        /// 网关轮询子服务限流规则清单（<c>GET /_viv/ratelimits</c>）的间隔（秒），默认 30。
        /// 配 &lt;= 0 用默认值。
        /// </summary>
        public int RateLimitDiscoveryIntervalSeconds { get; set; } = 30;

        /// <summary>
        /// 子服务规则清单连续拉取失败超过这个时长（秒）后，丢弃该服务上次拉到的规则，默认 300。
        /// 配 &lt;= 0 用默认值；最小 10 秒（避免一次抖动就把规则清空）。
        /// </summary>
        public int RateLimitDiscoveryStaleSeconds { get; set; } = 300;

        /// <summary>
        /// 单个自定义放行判定（<c>IVivRateLimitGate</c>）的超时（毫秒），默认 1000。
        /// 超时按放行处理并告警。配 &lt;= 0 用默认值。
        /// </summary>
        public int RateLimitGateTimeoutMilliseconds { get; set; } = 1000;
    }
}
