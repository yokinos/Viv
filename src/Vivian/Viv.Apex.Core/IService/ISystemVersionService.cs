using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Elysia.Request;
using Viv.Engine;

namespace Viv.Apex.Core.IService
{
    public interface ISystemVersionService
    {
        Task<VivApiResult> GetPageAsync(VersionPageRequest request);

        Task<VivApiResult> SaveAsync(SaveVersionRequest request);

        Task<VivApiResult> GetGrantsAsync(ApiIdRequest request);

        Task<VivApiResult> SaveGrantsAsync(SaveVersionGrantsRequest request);
    }
}
