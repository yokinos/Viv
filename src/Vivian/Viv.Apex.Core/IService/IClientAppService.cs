using Viv.Apex.Core.Entity.Dto.App;
using Viv.Elysia.Request;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    /// <summary>客户端应用的后台查询。列表不含密钥。</summary>
    public interface IClientAppService
    {
        Task<VivApiResult> GetPageAsync(AppPageRequest request);

        /// <summary>按 Id 取单个应用（不含密钥）。</summary>
        Task<VivApiResult> GetAppAsync(ApiIdRequest request);

        /// <summary>新增或更新应用。密钥由服务生成，只在新增的返回里出现一次。</summary>
        Task<VivApiResult> SaveAsync(SaveAppRequest request);

        /// <summary>某个应用的安装包版本分页。</summary>
        Task<VivApiResult> GetVersionPageAsync(AppVersionPageRequest request);

        /// <summary>新增或更新安装包版本。</summary>
        Task<VivApiResult> SaveVersionAsync(SaveAppVersionRequest request);

        /// <summary>软删安装包版本。全量上线的要先下线。</summary>
        Task<VivApiResult> DeleteVersionAsync(DeleteAppVersionRequest request);
    }
}
