using System.Numerics;
using Viv.Apex.Core.Entity.Dto.Org;
using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Org;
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
    public class OrgService : IOrgService
    {
        private readonly IVivContext _context;
        private readonly IUserRepository _users;
        private readonly IOrgRepository _orgs;
        private readonly IClientAppRepository _apps;
        private readonly IMenuRepository _menus;
        private readonly IMenuActionRepository _actions;
        private readonly ISystemVersionRepository _versions;

        public OrgService(
            IVivContext context,
            IUserRepository users,
            IOrgRepository orgs,
            IClientAppRepository apps,
            IMenuRepository menus,
            IMenuActionRepository actions,
            ISystemVersionRepository versions)
        {
            _context = context;
            _users = users;
            _orgs = orgs;
            _apps = apps;
            _menus = menus;
            _actions = actions;
            _versions = versions;
        }

        public async Task<VivApiResult> GetPageAsync(OrgPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var paged = await _orgs.GetOrgPagedListAsync(request);
            var all = await _orgs.ListOrgsAsync();
            var names = all.ToDictionary(x => x.Id, x => x.Name ?? string.Empty);
            var childCounts = all.GroupBy(x => x.ParentId).ToDictionary(g => g.Key, g => g.Count());

            var rows = new PagedList<OrgListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(org => new OrgListItem
                {
                    Id = org.Id,
                    ParentId = org.ParentId,
                    Name = org.Name ?? string.Empty,
                    OrgCode = org.OrgCode ?? string.Empty,
                    ParentName = org.ParentId == 0 ? null : names.GetValueOrDefault(org.ParentId),
                    Level = org.Level,
                    LogoUrl = org.LogoUrl,
                    OrgType = org.OrgType,
                    Remark = org.Remark,
                    Status = org.Status,
                    ChildCount = childCounts.GetValueOrDefault(org.Id)
                }).ToList()
            };

            return VivApiResult<PagedList<OrgListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveAsync(SaveOrgRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var name = request.Name.Trim();
            var code = request.OrgCode.Trim();

            var all = await _orgs.ListOrgsAsync();
            if (all.Any(x => x.Id != request.Id && string.Equals(x.OrgCode, code, StringComparison.Ordinal)))
                return VivApiResult.Failed("组织编码已被使用");

            AtOrg? parent = null;
            if (request.ParentId != 0)
            {
                parent = all.FirstOrDefault(x => x.Id == request.ParentId);
                if (parent is null)
                    return VivApiResult.Failed("上级组织不存在");
            }

            if (request.Id <= 0)
            {
                var created = new AtOrg
                {
                    Id = IdMagic.NextId(),
                    ParentId = request.ParentId,
                    Name = name,
                    OrgCode = code,
                    LogoUrl = BlankToNull(request.LogoUrl),
                    OrgType = request.OrgType,
                    Remark = BlankToNull(request.Remark),
                    Status = request.Status
                };
                created.OrgPath = BuildPath(parent, created.Id);
                created.Level = LevelOf(created.OrgPath);
                await _orgs.AddOrgAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var (existing, _) = await _orgs.GetOrgAsync(request.Id);
            if (existing is null)
                return VivApiResult.Failed("组织不存在");
            if (!string.Equals(existing.OrgCode, code, StringComparison.Ordinal))
                return VivApiResult.Failed("组织编码不能修改");

            var oldPath = existing.OrgPath ?? BuildPath(null, existing.Id);
            var parentPath = parent?.OrgPath ?? string.Empty;
            if (parent is not null && (parentPath == oldPath || parentPath.StartsWith(oldPath + ",", StringComparison.Ordinal)))
                return VivApiResult.Failed("不能把组织挂到自己的下级");

            existing.ParentId = request.ParentId;
            existing.Name = name;
            existing.LogoUrl = BlankToNull(request.LogoUrl);
            existing.OrgType = request.OrgType;
            existing.Remark = BlankToNull(request.Remark);
            existing.Status = request.Status;
            existing.OrgPath = BuildPath(parent, existing.Id);
            existing.Level = LevelOf(existing.OrgPath);
            await _orgs.UpdateOrgAsync(existing);

            if (!string.Equals(oldPath, existing.OrgPath, StringComparison.Ordinal))
            {
                foreach (var node in all.Where(x => x.Id != existing.Id && (x.OrgPath ?? string.Empty).StartsWith(oldPath + ",", StringComparison.Ordinal)))
                {
                    node.OrgPath = existing.OrgPath + node.OrgPath![oldPath.Length..];
                    node.Level = LevelOf(node.OrgPath);
                    await _orgs.UpdateOrgAsync(node);
                }
            }

            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var (org, _) = await _orgs.GetOrgAsync(request.Id);
            if (org is null)
                return VivApiResult.Failed("组织不存在");

            var children = await _orgs.GetOrgChildrenAsync(org.Id);
            if (children.Count > 0)
                return VivApiResult.Failed("请先删除下级组织");

            var rights = await _orgs.ListSellRightsAsync(org.Id);
            if (rights.Any(x => x.UsedPoints > 0))
                return VivApiResult.Failed("还有已使用的授权点数，不能删除");

            await _orgs.SoftDeleteOrgAsync(org.Id);
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetCeilingAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var (org, _) = await _orgs.GetOrgAsync(request.Id);
            if (org is null)
                return VivApiResult.Failed("组织不存在");

            var relations = await _orgs.GetRelationsByOrgAsync(org.Id);
            var byApp = relations.ToDictionary(x => x.ClientAppId);
            var output = new OrgCeilingOutput
            {
                OrgId = org.Id,
                Name = org.Name ?? string.Empty,
                OrgCode = org.OrgCode ?? string.Empty
            };

            foreach (var app in (await _apps.ListAppsAsync()).OrderBy(x => x.Id))
            {
                var menus = await _menus.GetByAppAsync(app.Id);
                var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
                byApp.TryGetValue(app.Id, out var relation);
                var menuMask = BitIndexMaskMagic.FromText(relation?.MaxMenuMask);
                var actionMask = BitIndexMaskMagic.FromText(relation?.MaxButtonMask);

                output.Apps.Add(new OrgAppCeiling
                {
                    ClientAppId = app.Id,
                    Name = app.Name ?? string.Empty,
                    AppKey = app.AppKey ?? string.Empty,
                    Included = relation is not null,
                    MenuBitIndexes = menus.Where(x => BitIndexMaskMagic.Has(menuMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    ActionBitIndexes = actions.Where(x => BitIndexMaskMagic.Has(actionMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    Menus = menus.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new OrgMenuOption
                    {
                        Id = x.Id,
                        ParentId = x.ParentId,
                        Title = x.Title ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList(),
                    Actions = actions.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new OrgActionOption
                    {
                        Id = x.Id,
                        MenuId = x.MenuId,
                        Name = x.Name ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList()
                });
            }

            return VivApiResult<OrgCeilingOutput>.Success(output);
        }

        public async Task<VivApiResult> SaveCeilingAsync(SaveOrgCeilingRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var (org, _) = await _orgs.GetOrgAsync(request.OrgId);
            if (org is null)
                return VivApiResult.Failed("组织不存在");

            var apps = (await _apps.ListAppsAsync()).ToDictionary(x => x.Id);
            var existing = (await _orgs.GetRelationsByOrgAsync(org.Id)).ToDictionary(x => x.ClientAppId);
            var wanted = new Dictionary<long, AtOrgAppRelation>();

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

                wanted[grant.ClientAppId] = new AtOrgAppRelation
                {
                    OrgId = org.Id,
                    ClientAppId = grant.ClientAppId,
                    MaxMenuMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedMenus.ToArray())),
                    MaxSubPageMask = BitIndexMaskMagic.ToText(BigInteger.Zero),
                    MaxButtonMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedActions.ToArray())),
                    Status = EmStatus.Enabled
                };
            }

            foreach (var row in existing.Values.Where(x => !wanted.ContainsKey(x.ClientAppId)))
                await _orgs.SoftDeleteRelationAsync(org.Id, row.ClientAppId);

            foreach (var (appId, next) in wanted)
            {
                if (!existing.TryGetValue(appId, out var row))
                {
                    next.Id = IdMagic.NextId();
                    await _orgs.AddRelationAsync(next);
                    continue;
                }

                row.MaxMenuMask = next.MaxMenuMask;
                row.MaxSubPageMask = next.MaxSubPageMask;
                row.MaxButtonMask = next.MaxButtonMask;
                row.Status = EmStatus.Enabled;
                await _orgs.UpdateRelationAsync(row);
            }

            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetSellRightsAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var (org, _) = await _orgs.GetOrgAsync(request.Id);
            if (org is null)
                return VivApiResult.Failed("组织不存在");

            var rights = await _orgs.ListSellRightsAsync(org.Id);
            var byVersion = rights.ToDictionary(x => x.SystemVersionId);
            var page = await _versions.GetPagedListAsync(new VersionPageRequest { PageIndex = 1, PageSize = 500 });
            var output = new OrgSellRightsOutput
            {
                OrgId = org.Id,
                Name = org.Name ?? string.Empty,
                OrgCode = org.OrgCode ?? string.Empty
            };

            foreach (var version in page.Items)
            {
                byVersion.TryGetValue(version.Id, out var right);
                output.Versions.Add(ToSellItem(version.Id, version.Name, version.Code, version.Status, right));
            }

            foreach (var right in rights.Where(x => output.Versions.All(row => row.SystemVersionId != x.SystemVersionId)))
            {
                var version = await _versions.GetAsync(right.SystemVersionId);
                output.Versions.Add(ToSellItem(
                    right.SystemVersionId,
                    version?.Name ?? string.Empty,
                    version?.Code ?? string.Empty,
                    version?.Status ?? EmStatus.Disabled,
                    right));
            }

            return VivApiResult<OrgSellRightsOutput>.Success(output);
        }

        public async Task<VivApiResult> SaveSellRightsAsync(SaveOrgSellRightsRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var (org, _) = await _orgs.GetOrgAsync(request.OrgId);
            if (org is null)
                return VivApiResult.Failed("组织不存在");

            var wanted = new Dictionary<long, OrgSellRightInput>();
            foreach (var item in request.Versions)
            {
                if (await _versions.GetAsync(item.SystemVersionId) is null)
                    return VivApiResult.Failed("版本不存在");
                wanted[item.SystemVersionId] = item;
            }

            var current = await _orgs.ListSellRightsAsync(org.Id);
            foreach (var right in current)
            {
                if (wanted.TryGetValue(right.SystemVersionId, out var next))
                {
                    if (next.TotalPoints < right.UsedPoints)
                        return VivApiResult.Failed("授权点数不能小于已用点数");
                    continue;
                }

                if (right.UsedPoints > 0)
                    return VivApiResult.Failed("已使用过的版本不能收回");
            }

            foreach (var right in current.Where(x => !wanted.ContainsKey(x.SystemVersionId)))
            {
                await WritePointLogAsync(right, -right.TotalPoints, 0, EmPointChangeType.Adjust, "收回售权");
                await _orgs.SoftDeleteSellRightAsync(right.Id);
            }

            foreach (var item in wanted.Values)
            {
                var remark = BlankToNull(item.Remark);
                var existing = current.FirstOrDefault(x => x.SystemVersionId == item.SystemVersionId);
                if (existing is null)
                {
                    var created = new AtOrgSystemVersion
                    {
                        Id = IdMagic.NextId(),
                        OrgId = org.Id,
                        SystemVersionId = item.SystemVersionId,
                        TotalPoints = item.TotalPoints,
                        UsedPoints = 0,
                        Remark = remark
                    };
                    await _orgs.AddSellRightAsync(created);
                    await WritePointLogAsync(created, item.TotalPoints, item.TotalPoints, EmPointChangeType.Recharge, remark);
                    continue;
                }

                var delta = item.TotalPoints - existing.TotalPoints;
                existing.TotalPoints = item.TotalPoints;
                existing.Remark = remark;
                await _orgs.UpdateSellRightAsync(existing);
                if (delta != 0)
                {
                    await WritePointLogAsync(
                        existing,
                        delta,
                        existing.TotalPoints - existing.UsedPoints,
                        delta > 0 ? EmPointChangeType.Recharge : EmPointChangeType.Adjust,
                        remark);
                }
            }

            return VivApiResult.Success();
        }

        private async Task WritePointLogAsync(AtOrgSystemVersion right, int delta, int balanceAfter, EmPointChangeType changeType, string? remark)
        {
            await _orgs.AddPointLogAsync(new AtOrgSystemVersionPointLog
            {
                Id = IdMagic.NextId(),
                OrgSystemVersionId = right.Id,
                OrgId = right.OrgId,
                SystemVersionId = right.SystemVersionId,
                ChangeType = changeType,
                Delta = delta,
                BalanceAfter = balanceAfter,
                Remark = remark,
                CreatedBy = _context.UserId
            });
        }

        private static OrgSellRightItem ToSellItem(long id, string? name, string? code, EmStatus status, AtOrgSystemVersion? right)
        {
            return new OrgSellRightItem
            {
                SystemVersionId = id,
                Name = name ?? string.Empty,
                Code = code ?? string.Empty,
                Status = status,
                Included = right is not null,
                TotalPoints = right?.TotalPoints ?? 0,
                UsedPoints = right?.UsedPoints ?? 0,
                Remark = right?.Remark
            };
        }

        private static string BuildPath(AtOrg? parent, long id)
        {
            if (parent is null || string.IsNullOrWhiteSpace(parent.OrgPath))
                return $"0,{id}";
            return $"{parent.OrgPath},{id}";
        }

        private static int LevelOf(string path)
            => Math.Max(0, path.Split(',', StringSplitOptions.RemoveEmptyEntries).Length - 1);

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
