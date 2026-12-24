using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    public interface ISystemVersionService
    {
        Task<VivApiResult> GetPageAsync(VersionPageRequest request);

        /// <summary>新增或更新版本，并替换它当前绑定的应用。</summary>
        Task<VivApiResult> SaveAsync(SaveVersionRequest request);
    }
}
