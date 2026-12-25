using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Viv.Engine.Http.Options;

namespace Viv.Engine.Http.RateLimit
{
    /// <summary>
    /// 子服务对外发布的限流规则清单（<c>GET /_viv/ratelimits</c>）。
    /// 由 <c>RunVivApi</c> 自动映射，网关轮询拉取；不是给业务客户端用的接口。
    ///
    /// <see cref="GeneratedAtUnixMs"/> 是清单生成时刻（进程启动时）：网关在同一服务有多个副本
    /// （滚动发布期间新旧版本并存）时取生成时刻最新的那一份。
    /// </summary>
    public sealed class VivRateLimitManifest
    {
        /// <summary>框架自动映射的清单端点路径（不经网关路由，仅内网直连服务可取）</summary>
        public const string EndpointPath = "/_viv/ratelimits";

        /// <summary>清单生成时刻（Unix 毫秒）</summary>
        public long GeneratedAtUnixMs { get; set; }

        /// <summary>规则列表（不含服务短名，网关拉取时按来源服务盖章）</summary>
        public List<VivRateLimitRule> Rules { get; set; } = [];
    }

    /// <summary>清单 JSON 序列化口径：写入端（<c>VivStartApiExtensions</c>）与读取端（网关规则发现）共用同一份。</summary>
    public static class VivRateLimitManifestJson
    {
        public static readonly JsonSerializerOptions Options = Create();

        private static JsonSerializerOptions Create()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }
}
