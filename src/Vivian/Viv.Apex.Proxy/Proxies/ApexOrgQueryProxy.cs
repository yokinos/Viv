using Viv.Apex.Proxy.Contracts;
using Viv.Apex.Proxy.Entity.Dto;
using Viv.Apex.Proxy.Entity.Vo;
using Viv.Apex.Proxy.Ports;
using Viv.Log;

namespace Viv.Apex.Proxy.Proxies
{
    /// <summary>Apex 组织代理：把 MagicOnion 客户端与失败语义收在一处。</summary>
    internal sealed class ApexOrgQueryProxy : IProxyApexOrgService
    {
        private readonly IApexOrgQueryService _client;
        private readonly ILoggerContract _logger;

        public ApexOrgQueryProxy(IApexOrgQueryService client, ILoggerContract logger)
        {
            _client = client;
            _logger = logger;
        }

        public async Task<OrgPage> GetOrgPageAsync(OrgPageRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            // 服务端还会再收敛一次；这里先挡住明显的非法值，避免发出去才发现
            var index = Math.Max(1, request.PageIndex);
            var size = Math.Clamp(request.PageSize, 1, 200);

            try
            {
                var reply = await _client
                    .GetOrgPageAsync(new GetOrgPageRequest { PageIndex = index, PageSize = size })
                    .ConfigureAwait(false);

                var items = reply.Items
                    .Select(x => new OrgItem(x.Id, x.ParentId, x.Name, x.OrgCode, x.Level, x.Enabled))
                    .ToList();

                return new OrgPage(items, reply.TotalCount, reply.TotalPages);
            }
            catch (Exception ex)
            {
                // 批处理路径不该拿到一个裸 RpcException：至少带上"第几页"的上下文
                _logger.Error($"取组织分页失败: page={index} size={size}", ex);
                throw;
            }
        }
    }
}
