using Viv.Elysia.Request;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    /// <summary>
    /// 权限编码目录：代码里声明了哪些编码。给后台配权限点时下拉选择用，
    /// 免得手打 <c>app:add</c> 拼错 —— 拼错不报错，只会在运行期表现成没权限。
    /// </summary>
    public interface IPermissionService
    {
        /// <summary>
        /// 权限编码树。分组来自 <see cref="Permissions"/> 的嵌套类，叶子是常量，
        /// <c>Kind</c> 区分模块（不带冒号）与动作（带冒号）。
        /// </summary>
        Task<VivApiResult> GetCatalogAsync(ApiEmptyRequest request);
    }
}
