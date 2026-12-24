using Viv.Apex.Core.IService;
using Viv.Elysia.Permission;
using Viv.Elysia.Request;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.Service
{
    /// <summary>
    /// 权限编码目录。数据源是代码常量（<see cref="Permissions"/>），不是库表 ——
    /// 它回答的是「这个版本的后端认哪些编码」，与某个应用实际配了哪些动作是两件事。
    ///
    /// <para>反射由 <see cref="PermissionCatalog"/> 完成并缓存，这里只做取数。</para>
    /// </summary>
    public class PermissionService : IPermissionService
    {
        public Task<VivApiResult> GetCatalogAsync(ApiEmptyRequest request)
        {
            var nodes = PermissionCatalog.Build(typeof(Permissions)).ToList();

            return Task.FromResult<VivApiResult>(VivApiResult<List<PermissionCatalogNode>>.Success(nodes));
        }
    }
}
