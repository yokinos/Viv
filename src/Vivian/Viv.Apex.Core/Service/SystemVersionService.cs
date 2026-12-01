using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Version;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Access;
using Viv.Contracts.Interface;
using Viv.Delusion.Generic;
using Viv.Delusion.Magic;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    public class SystemVersionService : ISystemVersionService
    {
        private readonly IVivContext _context;
        private readonly IUserRepository _users;
        private readonly ISystemVersionRepository _versions;
        private readonly IClientAppRepository _apps;
        private readonly IMenuRepository _menus;
        private readonly IMenuActionRepository _actions;

        public SystemVersionService(
            IVivContext context,
            IUserRepository users,
            ISystemVersionRepository versions,
            IClientAppRepository apps,
            IMenuRepository menus,
            IMenuActionRepository actions)
        {
            _context = context;
            _users = users;
            _versions = versions;
            _apps = apps;
            _menus = menus;
            _actions = actions;
        }

        public async Task<VivApiResult> GetPageAsync(VersionPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var paged = await _versions.GetPagedListAsync(request);
            var ids = paged.Items.Select(x => x.Id).ToList();
            var relations = await _versions.ListRelationsAsync(ids);
            var items = new List<VersionListItem>();

            foreach (var version in paged.Items)
            {
                var links = new List<VersionAppLink>();
                foreach (var relation in relations.Where(x => x.SystemVersionId == version.Id).OrderBy(x => x.ClientAppId))
                {
                    var picked = await IdsOfAsync(relation);
                    links.Add(new VersionAppLink
                    {
                        ClientAppId = relation.ClientAppId,
                        MenuIds = picked.MenuIds,
                        ActionIds = picked.ActionIds
                    });
                }

                items.Add(new VersionListItem
                {
                    Id = version.Id,
                    Name = version.Name ?? string.Empty,
                    Code = version.Code ?? string.Empty,
                    Price = version.Price,
                    ValidDays = version.ValidDays,
                    Description = version.Description,
                    Remark = version.Remark,
                    Status = version.Status,
                    Apps = links,
                    ClientAppIds = links.Select(x => x.ClientAppId).ToList(),
                    AppCount = links.Count
                });
            }

            var rows = new PagedList<VersionListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = items
            };

            return VivApiResult<PagedList<VersionListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveAsync(SaveVersionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var built = await BuildRelationsAsync(request.Apps);
            if (built.Error is not null)
                return VivApiResult.Failed(built.Error);

            var name = request.Name.Trim();
            var code = request.Code.Trim();
            var occupied = await _versions.FindByCodeAsync(code);
            if (occupied is not null && occupied.Id != request.Id)
                return VivApiResult.Failed("版本编码已被使用");

            long versionId;
            if (request.Id <= 0)
            {
                var created = new AtSystemVersion
                {
                    Id = IdMagic.NextId(),
                    Name = name,
                    Code = code,
                    Price = request.Price,
                    ValidDays = request.ValidDays,
                    Description = BlankToNull(request.Description),
                    Remark = BlankToNull(request.Remark),
                    Status = request.Status
                };
                await _versions.AddAsync(created);
                versionId = created.Id;
            }
            else
            {
                var existing = await _versions.GetAsync(request.Id);
                if (existing is null)
                    return VivApiResult.Failed("版本不存在");
                if (!string.Equals(existing.Code, code, StringComparison.Ordinal))
                    return VivApiResult.Failed("版本编码不能修改");

                existing.Name = name;
                existing.Price = request.Price;
                existing.ValidDays = request.ValidDays;
                existing.Description = BlankToNull(request.Description);
                existing.Remark = BlankToNull(request.Remark);
                existing.Status = request.Status;
                await _versions.UpdateAsync(existing);
                versionId = existing.Id;
            }

            await _versions.ReplaceRelationsAsync(versionId, built.Rows);
            return VivApiResult<long>.Success(versionId);
        }

        /// <summary>菜单 Id、动作 Id 必须属于该应用。对不上就整单拒绝。</summary>
        private async Task<(string? Error, List<AtSystemVersionAppRelation> Rows)> BuildRelationsAsync(List<VersionAppInput> apps)
        {
            var known = (await _apps.ListAppsAsync()).Select(x => x.Id).ToHashSet();
            var rows = new List<AtSystemVersionAppRelation>();

            foreach (var app in apps)
            {
                if (!known.Contains(app.ClientAppId))
                    return ("应用不存在", []);

                var menus = await _menus.GetByAppAsync(app.ClientAppId);
                var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
                var menuById = menus.ToDictionary(x => x.Id);
                var actionById = actions.ToDictionary(x => x.Id);
                var menuBits = new List<int>();
                var actionBits = new List<int>();

                foreach (var menuId in app.MenuIds)
                {
                    if (!menuById.TryGetValue(menuId, out var menu))
                        return ("菜单不属于该应用", []);
                    menuBits.Add(menu.BitIndex);
                }

                foreach (var actionId in app.ActionIds)
                {
                    if (!actionById.TryGetValue(actionId, out var action))
                        return ("动作不属于该应用", []);
                    actionBits.Add(action.BitIndex);
                }

                rows.Add(new AtSystemVersionAppRelation
                {
                    ClientAppId = app.ClientAppId,
                    MenuMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(menuBits.ToArray())),
                    SubPageMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask()),
                    ButtonMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(actionBits.ToArray())),
                    Status = EmStatus.Enabled
                });
            }

            return (null, rows);
        }

        private async Task<(List<long> MenuIds, List<long> ActionIds)> IdsOfAsync(AtSystemVersionAppRelation relation)
        {
            var menus = await _menus.GetByAppAsync(relation.ClientAppId);
            var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
            var menuMask = BitIndexMaskMagic.FromText(relation.MenuMask);
            var actionMask = BitIndexMaskMagic.FromText(relation.ButtonMask);

            return (
                menus.Where(x => BitIndexMaskMagic.Has(menuMask, x.BitIndex)).OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => x.Id).ToList(),
                actions.Where(x => BitIndexMaskMagic.Has(actionMask, x.BitIndex)).OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => x.Id).ToList());
        }

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
