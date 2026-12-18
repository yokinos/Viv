using Viv.Apex.Proxy.Contracts;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Apex.Proxy.Ports;
using Viv.Log;

namespace Viv.Apex.Proxy.Proxies
{
    /// <summary>Apex 租户代理：把 MagicOnion 客户端与失败语义收在一处。</summary>
    internal sealed class ApexTenantQueryProxy : IProxyApexTenantService
    {
        private readonly IApexTenantQueryService _client;
        private readonly ILoggerContract _logger;

        public ApexTenantQueryProxy(IApexTenantQueryService client, ILoggerContract logger)
        {
            _client = client;
            _logger = logger;
        }

        public async Task<TenantPage> GetTenantPageAsync(TenantPageRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            // 服务端还会再收敛一次；这里先挡住明显的非法值，避免发出去才发现
            var index = Math.Max(1, request.PageIndex);
            var size = Math.Clamp(request.PageSize, 1, 200);

            try
            {
                var reply = await _client
                    .GetTenantPageAsync(new GetTenantPageRequest { PageIndex = index, PageSize = size })
                    .ConfigureAwait(false);

                var items = reply.Items
                    .Select(x => new TenantItem(
                        x.Id,
                        x.OrgId,
                        x.CompanyId,
                        x.Name,
                        x.TenantCode,
                        x.Enabled,
                        x.ExpireTime))
                    .ToList();

                return new TenantPage(items, reply.TotalCount, reply.TotalPages);
            }
            catch (Exception ex)
            {
                // 批处理路径不该拿到一个裸 RpcException：至少带上"第几页"的上下文
                _logger.Error($"取租户分页失败: page={index} size={size}", ex);
                throw;
            }
        }
    }
}
