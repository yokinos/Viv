using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Viv.Engine.Hosting.Options;

namespace Viv.Engine.Gateway.RateLimit
{
    /// <summary>
    /// 单个 IP / CIDR 白名单条目。匹配前把 IPv4-mapped IPv6（<c>::ffff:10.0.0.1</c>）还原成 IPv4，
    /// 否则 <c>10.0.0.0/8</c> 会匹配不上。主机位不做要求（<c>10.1.2.3/8</c> 按 <c>10.0.0.0/8</c> 处理）。
    /// </summary>
    internal readonly struct RateLimitIpRange
    {
        private readonly byte[] _network;
        private readonly int _prefixLength;

        private RateLimitIpRange(byte[] network, int prefixLength)
        {
            _network = network;
            _prefixLength = prefixLength;
        }

        public bool Contains(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            var bytes = address.GetAddressBytes();
            if (bytes.Length != _network.Length)
            {
                return false;
            }

            var fullBytes = _prefixLength / 8;
            for (var i = 0; i < fullBytes; i++)
            {
                if (bytes[i] != _network[i])
                {
                    return false;
                }
            }

            var remainingBits = _prefixLength % 8;
            if (remainingBits == 0)
            {
                return true;
            }

            var mask = (byte)(0xFF << (8 - remainingBits));
            return (bytes[fullBytes] & mask) == (_network[fullBytes] & mask);
        }

        public static bool TryParse(string text, out RateLimitIpRange range)
        {
            range = default;
            var value = text.Trim();
            if (value.Length == 0)
            {
                return false;
            }

            var slash = value.IndexOf('/');
            var addressPart = slash >= 0 ? value[..slash] : value;
            if (!IPAddress.TryParse(addressPart, out var address))
            {
                return false;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            var maxPrefix = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
            var prefix = maxPrefix;
            if (slash >= 0)
            {
                var prefixPart = value[(slash + 1)..];
                if (!int.TryParse(prefixPart, NumberStyles.None, CultureInfo.InvariantCulture, out prefix) ||
                    prefix < 0 || prefix > maxPrefix)
                {
                    return false;
                }
            }

            range = new RateLimitIpRange(address.GetAddressBytes(), prefix);
            return true;
        }
    }

    /// <summary>
    /// 编译后的限流白名单（<c>viv.ratelimit.json</c> 的 <c>CustomRateLimit.Whitelist</c>）。
    /// 语义是「按维度豁免」：命中某个维度的白名单只跳过该维度的规则（不计数、不占配额），
    /// 不跨维度生效 —— 身份类白名单要等认证后才知道，认证前的 IP 防刷规则不可能被它绕过。
    /// 非法条目在编译期记入 <see cref="Errors"/> 并忽略，不影响其它条目与规则。
    /// </summary>
    internal sealed class RateLimitWhitelist
    {
        private readonly RateLimitIpRange[] _ipRanges;
        private readonly HashSet<string> _appIds;
        private readonly HashSet<string> _userIds;
        private readonly HashSet<string> _tenants;

        public IReadOnlyList<string> Errors { get; }

        private RateLimitWhitelist(
            RateLimitIpRange[] ipRanges,
            HashSet<string> appIds,
            HashSet<string> userIds,
            HashSet<string> tenants,
            IReadOnlyList<string> errors)
        {
            _ipRanges = ipRanges;
            _appIds = appIds;
            _userIds = userIds;
            _tenants = tenants;
            Errors = errors;
        }

        public static RateLimitWhitelist Compile(VivRateLimitWhitelist? options)
        {
            var errors = new List<string>();
            var ranges = new List<RateLimitIpRange>();

            foreach (var raw in options?.Ip ?? [])
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    errors.Add("Ip 白名单里有空条目，已忽略");
                    continue;
                }

                if (!RateLimitIpRange.TryParse(raw, out var range))
                {
                    errors.Add($"Ip 白名单条目不合法：'{raw}'，已忽略");
                    continue;
                }

                ranges.Add(range);
            }

            var appIds = CompileSet(options?.AppId, "AppId", errors);
            var userIds = CompileSet(options?.UserId, "UserId", errors);
            var tenants = CompileSet(options?.Tenant, "Tenant", errors);

            return new RateLimitWhitelist(ranges.ToArray(), appIds, userIds, tenants, errors);
        }

        private static HashSet<string> CompileSet(List<string>? items, string dimension, List<string> errors)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in items ?? [])
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    errors.Add($"{dimension} 白名单里有空条目，已忽略");
                    continue;
                }

                set.Add(raw.Trim());
            }

            return set;
        }

        /// <summary>该维度取值是否在白名单里（Custom / Global 维度没有白名单）</summary>
        public bool Contains(VivRateLimitDimension dimension, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            switch (dimension)
            {
                case VivRateLimitDimension.Ip:
                    return MatchIp(value);
                case VivRateLimitDimension.AppId:
                    return _appIds.Contains(value);
                case VivRateLimitDimension.User:
                    return _userIds.Contains(value);
                case VivRateLimitDimension.Tenant:
                    return _tenants.Contains(value);
                default:
                    return false;
            }
        }

        private bool MatchIp(string value)
        {
            if (_ipRanges.Length == 0 || !IPAddress.TryParse(value, out var address))
            {
                return false;
            }

            foreach (var range in _ipRanges)
            {
                if (range.Contains(address))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
