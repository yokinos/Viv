using System.Text.RegularExpressions;
using Viv.Nana.Abstractions.Options;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 命名与配置校验。tenant / namespace 名收口到 ASCII 字母数字与 <c>. _ -</c>：
    /// 这两段会拼进 topic 与订阅名，写错了要等连上 broker 才报错，不如启动期把话说死。
    /// </summary>
    internal static class PulsarTopology
    {
        private static readonly Regex ValidName = new("^[A-Za-z0-9._-]+$", RegexOptions.Compiled);

        public static PulsarNamespaceRef ValidateRef(string? tenant, string? @namespace, string source)
        {
            if (string.IsNullOrWhiteSpace(tenant) || !ValidName.IsMatch(tenant))
                throw new InvalidOperationException(
                    $"{source} 的 Pulsar Tenant 非法：「{tenant}」。只允许 ASCII 字母数字与 . _ -");

            if (string.IsNullOrWhiteSpace(@namespace) || !ValidName.IsMatch(@namespace))
                throw new InvalidOperationException(
                    $"{source} 的 Pulsar Namespace 非法：「{@namespace}」。只允许 ASCII 字母数字与 . _ -");

            return new PulsarNamespaceRef(tenant, @namespace);
        }

        public static void ValidateOptions(PulsarOptions? options)
        {
            if (options is null)
                throw new InvalidOperationException("NanaOptions.Pulsar 为空");

            if (string.IsNullOrWhiteSpace(options.ServiceUrl) || !Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out _))
                throw new InvalidOperationException($"Pulsar.ServiceUrl 非法：「{options.ServiceUrl}」");

            if (!string.IsNullOrWhiteSpace(options.AdminUrl)
                && (!Uri.TryCreate(options.AdminUrl, UriKind.Absolute, out var adminUri)
                    || (adminUri.Scheme != Uri.UriSchemeHttp && adminUri.Scheme != Uri.UriSchemeHttps)))
            {
                throw new InvalidOperationException(
                    $"Pulsar.AdminUrl 非法：「{options.AdminUrl}」。需要 http:// 或 https:// 的绝对地址（如 http://localhost:8080）");
            }

            ValidateRef(options.Tenant, options.Namespace, "Pulsar.Tenant/Namespace");
        }

        public static void ValidateTargets(IReadOnlyList<PulsarNamespaceRef>? targets, string source)
        {
            if (targets is null || targets.Count == 0)
                throw new InvalidOperationException(
                    $"{source} 返回的 AllTargets 为空：Pulsar 传输至少需要一个 tenant/namespace 目标");

            var seen = new HashSet<PulsarNamespaceRef>();
            foreach (var target in targets)
            {
                ValidateRef(target.Tenant, target.Namespace, source);
                if (!seen.Add(target))
                    throw new InvalidOperationException(
                        $"{source} 返回的 AllTargets 有重复目标：{target.Tenant}/{target.Namespace}");
            }
        }
    }
}
