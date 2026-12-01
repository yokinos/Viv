using Autofac.Features.Indexed;
using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Dto.Menu;
using Viv.Apex.Core.Entity.Vo.App;
using Viv.Apex.Core.Entity.Vo.Menu;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Access;
using Viv.Apex.Core.Module.Menu;
using Viv.Contracts.Interface;
using Viv.Delusion.Generic;
using Viv.Elysia.Request;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    /// <summary>
    /// 菜单服务。读：取数据、挑适配器、交给适配器组装；写：校验归属与技术栈，再落库。
    /// 路由结构由适配器决定（Vue 是嵌套树，别的端可能是平铺），服务不参与。
    /// </summary>
    public class MenuService : IMenuService
    {
        private readonly IVivContext _context;
        private readonly IUserRepository _users;
        private readonly IClientAppRepository _clientApps;
        private readonly IMenuRepository _menus;
        private readonly IMenuSubPageRepository _subPages;
        private readonly IMenuActionRepository _actions;
        private readonly IIndex<EmClientStack, IMenuRouteAdapter> _adapters;

        public MenuService(IVivContext context, IUserRepository users, IClientAppRepository clientApps, IMenuRepository menus,
            IMenuSubPageRepository subPages, IMenuActionRepository actions, IIndex<EmClientStack, IMenuRouteAdapter> adapters)
        {
            _context = context;
            _users = users;
            _clientApps = clientApps;
            _menus = menus;
            _subPages = subPages;
            _actions = actions;
            _adapters = adapters;
        }

        public async Task<VivApiResult> GetRouteTreeAsync()
        {
            var resolved = await ResolveAsync();
            if (resolved.Error is not null) return resolved.Error;

            var menus = await _menus.GetEnabledByAppAsync(resolved.AppId);
            var pages = menus.Count == 0
                ? []
                : await _subPages.GetByMenuIdsAsync(menus.Select(x => x.Id).ToList());

            return VivApiResult<object>.Success(resolved.Adapter!.BuildTree(menus, pages));
        }

        public async Task<VivApiResult> GetAdminPageAsync(AppMenuPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            var paged = await _menus.GetPagedAsync(request);
            var menuIds = paged.Items.Select(x => x.Id).ToList();
            var subPages = menuIds.Count == 0 ? [] : await _subPages.ListByMenuIdsAsync(menuIds);
            var actions = menuIds.Count == 0 ? [] : await _actions.ListByMenuIdsAsync(menuIds);
            var subPagesByMenu = subPages.ToLookup(x => x.MenuId);
            var actionsByMenu = actions.ToLookup(x => x.MenuId);

            foreach (var item in paged.Items)
            {
                item.SubPages = subPagesByMenu[item.Id]
                    .OrderBy(x => x.Sort)
                    .ThenBy(x => x.Id)
                    .Select(MenuSubPageAdmin.From)
                    .ToList();
                item.Actions = actionsByMenu[item.Id]
                    .OrderBy(x => x.Sort)
                    .ThenBy(x => x.Id)
                    .Select(MenuAdminAction.From)
                    .ToList();
            }

            return VivApiResult<PagedList<AppMenuRow>>.Success(paged);
        }

        public async Task<VivApiResult> GetMenuOptionsAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.Id);
            if (app.Error is not null) return app.Error;

            var menus = await _menus.GetByAppAsync(app.App!.Id);
            var options = menus
                .OrderBy(x => x.ParentId)
                .ThenBy(x => x.Sort)
                .ThenBy(x => x.Id)
                .Select(menu => new MenuOption
                {
                    Id = menu.Id,
                    ParentId = menu.ParentId,
                    Title = menu.Title ?? string.Empty,
                    Sort = menu.Sort,
                    Type = menu.Type
                })
                .ToList();

            return VivApiResult<List<MenuOption>>.Success(options);
        }

        public async Task<VivApiResult> GetPermissionTreeAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.Id);
            if (app.Error is not null) return app.Error;

            var menus = await _menus.GetByAppAsync(app.App!.Id);
            var actions = menus.Count == 0
                ? []
                : await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
            var actionsByMenu = actions.ToLookup(x => x.MenuId);
            var childrenByParent = menus.ToLookup(x => x.ParentId);
            var ids = menus.Select(x => x.Id).ToHashSet();

            List<NodeItem> Build(long parentId) => childrenByParent[parentId]
                .OrderBy(x => x.Sort)
                .ThenBy(x => x.Id)
                .Select(menu =>
                {
                    var children = Build(menu.Id);
                    children.AddRange(actionsByMenu[menu.Id]
                        .OrderBy(x => x.Sort)
                        .ThenBy(x => x.Id)
                        .Select(action => new NodeItem
                        {
                            Id = action.Id,
                            Title = action.Name ?? string.Empty,
                            Kind = EmPermissionNodeKind.Action
                        }));

                    return new NodeItem
                    {
                        Id = menu.Id,
                        Title = menu.Title ?? string.Empty,
                        Kind = menu.Type == EmMenuType.Directory
                            ? EmPermissionNodeKind.Directory
                            : EmPermissionNodeKind.Page,
                        Children = children
                    };
                })
                .ToList();

            var roots = menus
                .Where(menu => menu.ParentId <= 0 || !ids.Contains(menu.ParentId))
                .Select(menu => menu.ParentId)
                .Distinct()
                .SelectMany(Build)
                .GroupBy(node => node.Id)
                .Select(group => group.First())
                .OrderBy(node => menus.First(menu => menu.Id == node.Id).Sort)
                .ThenBy(node => node.Id)
                .ToList();

            return VivApiResult<List<NodeItem>>.Success(roots);
        }

        public async Task<VivApiResult> SaveForAppAsync(SaveAppMenuRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var resolved = await ResolveAppAsync(request.ClientAppId, requireEnabled: false);
            if (resolved.Error is not null) return resolved.Error;

            return await SaveCoreAsync(resolved.AppId, resolved.Adapter!, request);
        }

        public async Task<VivApiResult> DeleteForAppAsync(DeleteAppMenuRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            return await DeleteCoreAsync(app.App!.Id, request.Id);
        }

        public async Task<VivApiResult> SaveActionForAppAsync(SaveAppMenuActionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            var name = request.Name.Trim();
            var actionCode = NormalizeCode(request.ActionCode);

            // 动作只挂在页面菜单上（AtMenuAction.MenuId 外键），目录和子页面都不行
            var menu = await _menus.GetAsync(request.MenuId);
            if (menu is null || menu.ClientAppId != app.App!.Id)
                return VivApiResult.Failed("菜单不存在");
            if (menu.Type != EmMenuType.Page)
                return VivApiResult.Failed("只有页面菜单可以维护动作");

            if (request.Id > 0)
            {
                var existing = await _actions.GetAsync(request.Id);
                if (existing is null || existing.MenuId != menu.Id)
                    return VivApiResult.Failed("动作不存在");

                existing.Name = name;
                existing.ActionCode = actionCode;
                existing.Sort = request.Sort;
                existing.Remark = request.Remark;
                existing.Status = request.Status;

                await _actions.UpdateAsync(existing);
            }
            else
            {
                await _actions.AddAsync(new AtMenuAction
                {
                    MenuId = menu.Id,
                    BitIndex = await _actions.NextBitIndexAsync(menu.ClientAppId),
                    Name = name,
                    ActionCode = actionCode,
                    Sort = request.Sort,
                    Remark = request.Remark,
                    Status = request.Status
                });
            }

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> DeleteActionForAppAsync(DeleteAppMenuActionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            var action = await _actions.GetAsync(request.Id);
            if (action is null)
                return VivApiResult.Failed("动作不存在");

            // 归属校验：动作 -> 菜单 -> 应用，防止拿别的应用的动作 Id 来删
            var menu = await _menus.GetAsync(action.MenuId);
            if (menu is null || menu.ClientAppId != app.App!.Id)
                return VivApiResult.Failed("动作不存在");

            await _actions.SoftDeleteAsync(action.Id);

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> SaveSubPageForAppAsync(SaveAppMenuSubPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            var title = request.Title.Trim();

            // 子页面依附页面菜单（AtMenuSubPage.MenuId 外键），目录不能有子页面
            var menu = await _menus.GetAsync(request.MenuId);
            if (menu is null || menu.ClientAppId != app.App!.Id)
                return VivApiResult.Failed("菜单不存在");
            if (menu.Type != EmMenuType.Page)
                return VivApiResult.Failed("只有页面菜单可以维护子页面");

            if (!_adapters.TryGetValue(app.App.ClientStack, out var adapter) || adapter is null)
                return VivApiResult.Failed("该客户端没有对应的菜单适配器");
            if (!adapter.IsValidConfig(request.RouteConfig))
                return VivApiResult.Failed("路由配置格式不正确");

            if (request.Id > 0)
            {
                var existing = await _subPages.GetAsync(request.Id);
                if (existing is null || existing.MenuId != menu.Id)
                    return VivApiResult.Failed("子页面不存在");

                existing.Title = title;
                existing.Sort = request.Sort;
                existing.IsVisible = request.IsVisible;
                existing.RouteConfig = request.RouteConfig;
                existing.Remark = request.Remark;
                existing.Status = request.Status;

                await _subPages.UpdateAsync(existing);
            }
            else
            {
                await _subPages.AddAsync(new AtMenuSubPage
                {
                    MenuId = menu.Id,
                    Title = title,
                    Sort = request.Sort,
                    IsVisible = request.IsVisible,
                    RouteConfig = request.RouteConfig,
                    Remark = request.Remark,
                    Status = request.Status
                });
            }

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> DeleteSubPageForAppAsync(DeleteAppMenuSubPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var app = await RequireAppAsync(request.ClientAppId);
            if (app.Error is not null) return app.Error;

            var subPage = await _subPages.GetAsync(request.Id);
            if (subPage is null)
                return VivApiResult.Failed("子页面不存在");

            // 归属校验：子页面 -> 菜单 -> 应用
            var menu = await _menus.GetAsync(subPage.MenuId);
            if (menu is null || menu.ClientAppId != app.App!.Id)
                return VivApiResult.Failed("子页面不存在");

            await _subPages.SoftDeleteAsync(subPage.Id);

            return VivApiResult.Success();
        }

        private async Task<VivApiResult> SaveCoreAsync(long appId, IMenuRouteAdapter adapter, SaveMenuRequest request)
        {
            var title = request.Title.Trim();
            var menuCode = NormalizeCode(request.MenuCode);

            // 路由配置必须能被当前技术栈解释，否则坏 JSON 要到客户端渲染时才暴露
            if (!adapter.IsValidConfig(request.RouteConfig))
                return VivApiResult.Failed("路由配置格式不正确");

            AtMenu? existing = null;
            if (request.Id > 0)
            {
                existing = await _menus.GetAsync(request.Id);
                if (existing is null || existing.ClientAppId != appId)
                    return VivApiResult.Failed("菜单不存在");

                if (await IsDescendantAsync(request.ParentId, request.Id))
                    return VivApiResult.Failed("不能挂到自己的子菜单下");
            }

            if (request.ParentId > 0)
            {
                var parent = await _menus.GetAsync(request.ParentId);
                if (parent is null || parent.ClientAppId != appId)
                    return VivApiResult.Failed("父菜单不存在");
            }

            if (existing is null)
            {
                await _menus.AddAsync(new AtMenu
                {
                    ClientAppId = appId,
                    ParentId = request.ParentId,
                    BitIndex = await _menus.NextBitIndexAsync(appId),
                    Title = title,
                    MenuCode = menuCode,
                    Type = request.Type,
                    Icon = request.Icon,
                    Sort = request.Sort,
                    IsVisible = request.IsVisible,
                    RouteConfig = request.RouteConfig,
                    Description = request.Description,
                    Status = request.Status
                });
            }
            else
            {
                existing.ParentId = request.ParentId;
                existing.Title = title;
                existing.MenuCode = menuCode;
                existing.Type = request.Type;
                existing.Icon = request.Icon;
                existing.Sort = request.Sort;
                existing.IsVisible = request.IsVisible;
                existing.RouteConfig = request.RouteConfig;
                existing.Description = request.Description;
                existing.Status = request.Status;

                await _menus.UpdateAsync(existing);
            }

            return VivApiResult.Success();
        }

        private async Task<VivApiResult> DeleteCoreAsync(long appId, long menuId)
        {
            var menu = await _menus.GetAsync(menuId);
            if (menu is null || menu.ClientAppId != appId)
                return VivApiResult.Failed("菜单不存在");

            // 有子菜单就先删子菜单，避免删完父节点留下挂不上的孤儿节点
            if (await _menus.HasChildrenAsync(menuId))
                return VivApiResult.Failed("请先删除子菜单");

            await _subPages.SoftDeleteByMenuAsync(menuId);
            await _actions.SoftDeleteByMenuAsync(menuId);
            await _menus.SoftDeleteAsync(menuId);

            return VivApiResult.Success();
        }

        /// <summary>菜单属于当前客户端应用，应用取到了、适配器也取到了才算就绪</summary>
        private Task<(long AppId, IMenuRouteAdapter? Adapter, VivApiResult? Error)> ResolveAsync()
            => ResolveAppAsync(_context.AppId, requireEnabled: true);

        /// <summary>按显式应用 Id 解析。后台维护允许停用的应用，登录下发不允许。</summary>
        private async Task<(long AppId, IMenuRouteAdapter? Adapter, VivApiResult? Error)> ResolveAppAsync(long appId, bool requireEnabled)
        {
            var loaded = await RequireAppAsync(appId, missingAsDisabled: requireEnabled);
            if (loaded.Error is not null)
                return (0, null, loaded.Error);

            var app = loaded.App!;
            if (requireEnabled && app.Status != EmStatus.Enabled)
                return (app.Id, null, VivApiResult.Failed("客户端不存在或已停用"));

            // 适配器按客户端技术栈注册（keyed），这里按目标应用挑一个
            if (!_adapters.TryGetValue(app.ClientStack, out var adapter) || adapter is null)
                return (app.Id, null, VivApiResult.Failed("该客户端没有对应的菜单适配器"));

            return (app.Id, adapter, null);
        }

        private async Task<(AtClientApp? App, VivApiResult? Error)> RequireAppAsync(long appId, bool missingAsDisabled = false)
        {
            if (appId <= 0)
                return (null, VivApiResult.Failed("缺少客户端标识"));

            var app = await _clientApps.GetAppAsync(appId);
            if (app is null)
                return (null, VivApiResult.Failed(missingAsDisabled ? "客户端不存在或已停用" : "客户端不存在"));

            return (app, null);
        }

        /// <summary>编码去空白。空串当没填，避免库里留下和 null 不等价的空编码。</summary>
        private static string? NormalizeCode(string? code)
        {
            var text = code?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>candidateParentId 是不是 menuId 的后代（防止把父级挂到自己下面成环）</summary>
        private async Task<bool> IsDescendantAsync(long candidateParentId, long menuId)
        {
            var current = candidateParentId;
            var guard = 0;

            while (current > 0 && guard++ < 100)
            {
                if (current == menuId) return true;

                var parent = await _menus.GetAsync(current);
                if (parent is null) return false;

                current = parent.ParentId;
            }

            return false;
        }
    }
}
