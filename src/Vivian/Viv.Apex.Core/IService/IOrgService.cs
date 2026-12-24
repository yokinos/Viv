using Viv.Apex.Core.Entity.Dto.Org;
using Viv.Elysia.Request;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    public interface IOrgService
    {
        Task<VivApiResult> GetPageAsync(OrgPageRequest request);

        Task<VivApiResult> SaveAsync(SaveOrgRequest request);

        Task<VivApiResult> DeleteAsync(ApiIdRequest request);

        Task<VivApiResult> GetCeilingAsync(ApiIdRequest request);

        Task<VivApiResult> SaveCeilingAsync(SaveOrgCeilingRequest request);

        Task<VivApiResult> GetSellRightsAsync(ApiIdRequest request);

        Task<VivApiResult> SaveSellRightsAsync(SaveOrgSellRightsRequest request);
    }
}
