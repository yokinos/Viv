using System.Numerics;
using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Version;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Access;
using Viv.Contracts.Interface;
using Viv.Delusion.Generic;
using Viv.Delusion.Magic;
using Viv.Elysia.Request;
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
            var counts = relations.GroupBy(x => x.SystemVersionId).ToDictionary(g => g.Key, g => g.Count());

            var rows = new PagedList<VersionListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(version => new VersionListItem
                {
                    Id = version.Id,
                    Name = version.Name ?? string.Empty,
                    Code = version.Code ?? string.Empty,
                    Price = version.Price,
                    ValidDays = version.ValidDays,
                    Description = version.Description,
                    Remark = version.Remark,
                    Status = version.Status,
                    AppCount = counts.GetValueOrDefault(version.Id)
                }).ToList()
            };

            return VivApiResult<PagedList<VersionListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveAsync(SaveVersionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var name = request.Name.Trim();
            var code = request.Code.Trim();

            var occupied = await _versions.FindByCodeAsync(code);
            if (occupied is not null && occupied.Id != request.Id)
                return VivApiResult.Failed("版本编码已被使用");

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
                return VivApiResult<long>.Success(created.Id);
            }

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
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> GetGrantsAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var version = await _versions.GetAsync(request.Id);
            if (version is null)
                return VivApiResult.Failed("版本不存在");

            var relations = await _versions.ListRelationsAsync([version.Id]);
            var byApp = relations.ToDictionary(x => x.ClientAppId);
            var apps = await _apps.ListAppsAsync();
            var output = new VersionGrantsOutput
            {
                VersionId = version.Id,
                Name = version.Name ?? string.Empty,
                Code = version.Code ?? string.Empty
            };

            foreach (var app in apps.OrderBy(x => x.Id))
            {
                var menus = await _menus.GetByAppAsync(app.Id);
                var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
                byApp.TryGetValue(app.Id, out var relation);
                var menuMask = BitIndexMaskMagic.FromText(relation?.MenuMask);
                var actionMask = BitIndexMaskMagic.FromText(relation?.ButtonMask);

                output.Apps.Add(new VersionAppGrant
                {
                    ClientAppId = app.Id,
                    Name = app.Name ?? string.Empty,
                    AppKey = app.AppKey ?? string.Empty,
                    Included = relation is not null,
                    MenuBitIndexes = menus.Where(x => BitIndexMaskMagic.Has(menuMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    ActionBitIndexes = actions.Where(x => BitIndexMaskMagic.Has(actionMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    Menus = menus.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new VersionMenuOption
                    {
                        Id = x.Id,
                        ParentId = x.ParentId,
                        Title = x.Title ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList(),
                    Actions = actions.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new VersionActionOption
                    {
                        Id = x.Id,
                        MenuId = x.MenuId,
                        Name = x.Name ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList()
                });
            }

            return VivApiResult<VersionGrantsOutput>.Success(output);
        }

        public async Task<VivApiResult> SaveGrantsAsync(SaveVersionGrantsRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var version = await _versions.GetAsync(request.VersionId);
            if (version is null)
                return VivApiResult.Failed("版本不存在");

            var apps = (await _apps.ListAppsAsync()).ToDictionary(x => x.Id);
            var rows = new List<AtSystemVersionAppRelation>();

            foreach (var grant in request.Apps)
            {
                if (!apps.ContainsKey(grant.ClientAppId))
                    return VivApiResult.Failed("应用不存在");

                var menus = await _menus.GetByAppAsync(grant.ClientAppId);
                var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
                var menuBits = menus.Select(x => x.BitIndex).ToHashSet();
                var actionBits = actions.Select(x => x.BitIndex).ToHashSet();
                var pickedMenus = grant.MenuBitIndexes.Distinct().ToList();
                var pickedActions = grant.ActionBitIndexes.Distinct().ToList();
                if (pickedMenus.Any(bit => !menuBits.Contains(bit)))
                    return VivApiResult.Failed("菜单权限位不属于该应用");
                if (pickedActions.Any(bit => !actionBits.Contains(bit)))
                    return VivApiResult.Failed("动作权限位不属于该应用");

                rows.Add(new AtSystemVersionAppRelation
                {
                    ClientAppId = grant.ClientAppId,
                    MenuMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedMenus.ToArray())),
                    SubPageMask = BitIndexMaskMagic.ToText(BigInteger.Zero),
                    ButtonMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedActions.ToArray())),
                    Status = EmStatus.Enabled
                });
            }

            await _versions.ReplaceRelationsAsync(version.Id, rows);
            return VivApiResult.Success();
        }

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
