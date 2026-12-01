using Viv.Apex.Core.Entity.Dto.User;
using Viv.Apex.Core.Entity.Vo.User;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Access;
using Viv.Contracts.Interface;
using Viv.Delusion.Generic;
using Viv.Delusion.Magic;
using Viv.Delusion.Security;
using Viv.Elysia.Request;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    public class UserService : IUserService
    {
        private readonly IMenuService _menu;
        private readonly IVivContext _context;
        private readonly IUserRepository _users;
        private readonly IClientAppRepository _apps;
        private readonly IMenuRepository _menus;
        private readonly IMenuActionRepository _actions;
        private readonly IUserGrantCache _grants;

        public UserService(
            IMenuService menu,
            IVivContext context,
            IUserRepository users,
            IClientAppRepository apps,
            IMenuRepository menus,
            IMenuActionRepository actions,
            IUserGrantCache grants)
        {
            _menu = menu;
            _context = context;
            _users = users;
            _apps = apps;
            _menus = menus;
            _actions = actions;
            _grants = grants;
        }

        public async Task<VivApiResult> GetLoginDataAsync(ApiEmptyRequest request)
        {
            var output = new GetLoginDataOutput();

            // 菜单跟着登录一次下发，省掉登录后再拉一次；取不到就留空，不挡登录
            var routes = await _menu.GetRouteTreeAsync();
            if (routes is VivApiResult<object> typed)
                output.Routes = typed.Data;

            return VivApiResult.Success(output);
        }

        public async Task<VivApiResult> GetUserAsync(GetUserRequest request)
        {
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetStaffPageAsync(StaffPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var paged = await _users.GetUserPagedListAsync(request);
            var ids = paged.Items.Select(x => x.Id).ToList();
            var relations = await _users.ListRelationsByUsersAsync(ids);
            var roleIds = relations.Select(x => x.RoleId).Distinct().ToList();
            var roles = new Dictionary<long, string>();
            foreach (var roleId in roleIds)
            {
                var role = await _users.GetRoleAsync(roleId);
                if (role is not null) roles[role.Id] = role.Name ?? string.Empty;
            }

            var namesByUser = relations
                .GroupBy(x => x.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => roles.GetValueOrDefault(x.RoleId))
                        .Where(name => !string.IsNullOrEmpty(name))
                        .Cast<string>()
                        .ToList());

            var rows = new PagedList<StaffListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(user => new StaffListItem
                {
                    Id = user.Id,
                    Name = user.Name ?? string.Empty,
                    NickName = user.NickName,
                    Phone = user.Phone,
                    IsSuperAdmin = user.IsSuperAdmin,
                    Status = user.Status,
                    RoleNames = namesByUser.GetValueOrDefault(user.Id) ?? []
                }).ToList()
            };

            return VivApiResult<PagedList<StaffListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveStaffAsync(SaveStaffRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var name = request.Name.Trim();
            var phone = request.Phone.Trim();
            var password = request.Password?.Trim();

            var occupiedName = await _users.FindByNameAsync(EmUserType.Master, name);
            if (occupiedName is not null && occupiedName.Id != request.Id)
                return VivApiResult.Failed("登录名已被使用");

            var occupiedPhone = await _users.GetUserByPhoneAsync(phone, EmUserType.Master, 0);
            if (occupiedPhone is not null && occupiedPhone.Id != request.Id)
                return VivApiResult.Failed("手机号已被使用");

            if (request.Id <= 0)
            {
                var (hash, salt) = PasswordHash.Hash(password!);
                var created = new AtUser
                {
                    Id = IdMagic.NextId(),
                    UserType = EmUserType.Master,
                    Name = name,
                    NickName = BlankToNull(request.NickName),
                    Phone = phone,
                    Password = hash,
                    Salt = salt,
                    IsSuperAdmin = false,
                    Status = request.Status
                };
                await _users.AddUserAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _users.GetUserAsync(request.Id);
            if (existing is null || existing.UserType != EmUserType.Master)
                return VivApiResult.Failed("员工不存在");

            if (existing.Id == _context.UserId && request.Status != EmStatus.Enabled)
                return VivApiResult.Failed("不能停用自己");

            existing.Name = name;
            existing.NickName = BlankToNull(request.NickName);
            existing.Phone = phone;
            if (!existing.IsSuperAdmin)
                existing.Status = request.Status;

            if (!string.IsNullOrEmpty(password))
            {
                var (hash, salt) = PasswordHash.Hash(password);
                existing.Password = hash;
                existing.Salt = salt;
            }

            await _users.UpdateUserAsync(existing);
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> GetStaffRolesAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var user = await _users.GetUserAsync(request.Id);
            if (user is null || user.UserType != EmUserType.Master)
                return VivApiResult.Failed("员工不存在");

            var roles = await _users.GetUserRolesAsync(request.Id);
            return VivApiResult<StaffRolesOutput>.Success(new StaffRolesOutput
            {
                RoleIds = roles.Select(x => x.Id).ToList()
            });
        }

        public async Task<VivApiResult> SaveStaffRolesAsync(SaveStaffRolesRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var user = await _users.GetUserAsync(request.UserId);
            if (user is null || user.UserType != EmUserType.Master)
                return VivApiResult.Failed("员工不存在");

            var roleIds = request.RoleIds.Distinct().ToList();
            foreach (var roleId in roleIds)
            {
                var role = await _users.GetRoleAsync(roleId);
                if (role is null || role.UserType != EmUserType.Master)
                    return VivApiResult.Failed("角色不存在");
            }

            await _users.ReplaceUserRolesAsync(user.Id, roleIds);
            await _grants.InvalidateUserAsync(user.Id);
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetRolePageAsync(RolePageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var paged = await _users.GetRolePagedListAsync(request);
            var ids = paged.Items.Select(x => x.Id).ToList();
            var grants = await _users.ListRoleAppsAsync(ids);
            var counts = grants.GroupBy(x => x.RoleId).ToDictionary(g => g.Key, g => g.Count());
            var rows = new PagedList<RoleListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(role => new RoleListItem
                {
                    Id = role.Id,
                    Name = role.Name ?? string.Empty,
                    RoleCode = role.RoleCode ?? string.Empty,
                    Remark = role.Remark,
                    Status = role.Status,
                    AppCount = counts.GetValueOrDefault(role.Id)
                }).ToList()
            };

            return VivApiResult<PagedList<RoleListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveRoleAsync(SaveRoleRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var name = request.Name.Trim();
            var code = request.RoleCode.Trim();

            var occupied = await _users.FindRoleByCodeAsync(EmUserType.Master, code);
            if (occupied is not null && occupied.Id != request.Id)
                return VivApiResult.Failed("角色编码已被使用");

            if (request.Id <= 0)
            {
                var created = new AtUserRole
                {
                    Id = IdMagic.NextId(),
                    Name = name,
                    RoleCode = code,
                    UserType = EmUserType.Master,
                    Remark = BlankToNull(request.Remark),
                    Status = request.Status
                };
                await _users.AddRoleAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _users.GetRoleAsync(request.Id);
            if (existing is null || existing.UserType != EmUserType.Master)
                return VivApiResult.Failed("角色不存在");

            var statusChanged = existing.Status != request.Status;
            existing.Name = name;
            existing.RoleCode = code;
            existing.Remark = BlankToNull(request.Remark);
            existing.Status = request.Status;
            await _users.UpdateRoleAsync(existing);
            if (statusChanged)
                await InvalidateHoldersAsync(existing.Id);
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> GetRoleGrantsAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var role = await _users.GetRoleAsync(request.Id);
            if (role is null || role.UserType != EmUserType.Master)
                return VivApiResult.Failed("角色不存在");

            var relations = await _users.ListRoleAppsAsync([role.Id]);
            var byApp = relations.ToDictionary(x => x.ClientAppId);
            var output = new RoleGrantsOutput
            {
                RoleId = role.Id,
                Name = role.Name ?? string.Empty,
                RoleCode = role.RoleCode ?? string.Empty
            };

            foreach (var app in (await _apps.ListAppsAsync()).OrderBy(x => x.Id))
            {
                var menus = await _menus.GetByAppAsync(app.Id);
                var actions = await _actions.ListByMenuIdsAsync(menus.Select(x => x.Id).ToList());
                byApp.TryGetValue(app.Id, out var relation);
                var menuMask = BitIndexMaskMagic.FromText(relation?.MenuMask);
                var actionMask = BitIndexMaskMagic.FromText(relation?.ButtonMask);

                output.Apps.Add(new RoleAppGrant
                {
                    ClientAppId = app.Id,
                    Name = app.Name ?? string.Empty,
                    AppKey = app.AppKey ?? string.Empty,
                    Included = relation is not null,
                    MenuBitIndexes = menus.Where(x => BitIndexMaskMagic.Has(menuMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    ActionBitIndexes = actions.Where(x => BitIndexMaskMagic.Has(actionMask, x.BitIndex)).Select(x => x.BitIndex).Distinct().ToList(),
                    Menus = menus.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new RoleMenuOption
                    {
                        Id = x.Id,
                        ParentId = x.ParentId,
                        Title = x.Title ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList(),
                    Actions = actions.OrderBy(x => x.Sort).ThenBy(x => x.Id).Select(x => new RoleActionOption
                    {
                        Id = x.Id,
                        MenuId = x.MenuId,
                        Name = x.Name ?? string.Empty,
                        BitIndex = x.BitIndex,
                        Status = x.Status
                    }).ToList()
                });
            }

            return VivApiResult<RoleGrantsOutput>.Success(output);
        }

        public async Task<VivApiResult> SaveRoleGrantsAsync(SaveRoleGrantsRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;

            var role = await _users.GetRoleAsync(request.RoleId);
            if (role is null || role.UserType != EmUserType.Master)
                return VivApiResult.Failed("角色不存在");

            var apps = (await _apps.ListAppsAsync()).ToDictionary(x => x.Id);
            var rows = new List<AtUserRoleApp>();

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

                rows.Add(new AtUserRoleApp
                {
                    ClientAppId = grant.ClientAppId,
                    MenuMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedMenus.ToArray())),
                    ButtonMask = BitIndexMaskMagic.ToText(BitIndexMaskMagic.CreateMask(pickedActions.ToArray())),
                    Status = EmStatus.Enabled
                });
            }

            await _users.ReplaceRoleAppsAsync(role.Id, rows);
            await InvalidateHoldersAsync(role.Id);
            return VivApiResult.Success();
        }

        private async Task InvalidateHoldersAsync(long roleId)
        {
            foreach (var userId in await _users.ListUserIdsByRoleAsync(roleId))
                await _grants.InvalidateUserAsync(userId);
        }

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
