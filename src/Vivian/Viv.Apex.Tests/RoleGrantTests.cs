using Viv.Apex.Core.Entity.CacheBucket;
using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Dto.User;
using Viv.Apex.Core.Entity.Vo.App;
using Viv.Apex.Core.Entity.Vo.User;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Service;
using Viv.Contracts.Interface;
using Viv.Contracts.Models;
using Viv.Delusion.Generic;
using Viv.Elysia.Interface;
using Viv.Elysia.Request;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Tests
{
    public class RoleGrantTests
    {
        [Fact]
        public async Task 非超管不能保存角色授权()
        {
            var users = NewStore();
            users.Operator = new AtUser { Id = 7, Status = EmStatus.Enabled };
            var service = Service(users);

            var result = await service.SaveRoleGrantsAsync(new SaveRoleGrantsRequest { RoleId = 9 });

            Assert.Equal("无权操作", result.Message);
            Assert.Empty(users.Grants);
        }

        [Fact]
        public async Task 保存按应用记下掩码_没提交的应用被拿掉_并清掉持有人缓存()
        {
            var users = NewStore();
            users.Grants.Add(new AtUserRoleApp { RoleId = 9, ClientAppId = 2, MenuMask = "1", ButtonMask = "1" });
            var service = Service(users);

            var result = await service.SaveRoleGrantsAsync(new SaveRoleGrantsRequest
            {
                RoleId = 9,
                Apps =
                [
                    new RoleAppGrantInput
                    {
                        ClientAppId = 1,
                        MenuBitIndexes = [1],
                        ActionBitIndexes = [0]
                    }
                ]
            });

            Assert.Equal(200, result.Code);
            var row = Assert.Single(users.Grants);
            Assert.Equal(1, row.ClientAppId);
            Assert.Equal("2", row.MenuMask);
            Assert.Equal("1", row.ButtonMask);
            Assert.Equal([3L, 4L], users.Cleared);
        }

        [Fact]
        public async Task 不属于该应用的动作位拒绝且不改已有授权()
        {
            var users = NewStore();
            users.Grants.Add(new AtUserRoleApp { RoleId = 9, ClientAppId = 1, MenuMask = "1", ButtonMask = "0" });
            var service = Service(users);

            var result = await service.SaveRoleGrantsAsync(new SaveRoleGrantsRequest
            {
                RoleId = 9,
                Apps = [new RoleAppGrantInput { ClientAppId = 1, ActionBitIndexes = [9] }]
            });

            Assert.Equal("动作权限位不属于该应用", result.Message);
            Assert.Equal("1", Assert.Single(users.Grants).MenuMask);
            Assert.Empty(users.Cleared);
        }

        [Fact]
        public async Task 读取时把掩码还原成位号()
        {
            var users = NewStore();
            users.Grants.Add(new AtUserRoleApp { RoleId = 9, ClientAppId = 1, MenuMask = "1", ButtonMask = "1" });
            var service = Service(users);

            var result = await service.GetRoleGrantsAsync(new ApiIdRequest { Id = 9 });

            var data = Assert.IsType<RoleGrantsOutput>(Assert.IsType<VivApiResult<RoleGrantsOutput>>(result).Data);
            var shop = Assert.Single(data.Apps, app => app.ClientAppId == 1);
            var other = Assert.Single(data.Apps, app => app.ClientAppId == 2);
            Assert.True(shop.Included);
            Assert.False(other.Included);
            Assert.Equal([0], shop.MenuBitIndexes);
            Assert.Equal([0], shop.ActionBitIndexes);
        }

        private static UserService Service(Store users)
            => new(new MenuStub(), new ContextProbe { UserId = users.Operator?.Id ?? 0 }, users, new AppCatalog(), new MenuCatalog(), new ActionCatalog(), users);

        private static Store NewStore() => new()
        {
            Operator = new AtUser { Id = 7, Status = EmStatus.Enabled, IsSuperAdmin = true },
            Role = new AtUserRole { Id = 9, Name = "店长", RoleCode = "shop-manager", UserType = EmUserType.Master },
            Holders = [3, 4]
        };

        private sealed class ContextProbe : IVivContext
        {
            public long UserId { get; init; }
            public long AppId => 0;
            public long SubjectId => 0;
            public string TraceId => string.Empty;
            public IVivContextAccessor VivContextAccessor => throw new NotSupportedException();
            public void SetSnapshot(VivContextContent model) { }
            public void Clear() { }
            public VivContextContent? GetRawSnapshot() => null;
        }

        private sealed class Store : IUserRepository, IUserGrantCache
        {
            public AtUser? Operator { get; set; }
            public AtUserRole? Role { get; init; }
            public List<long> Holders { get; init; } = [];
            public List<AtUserRoleApp> Grants { get; } = [];
            public List<long> Cleared { get; } = [];

            public Task InvalidateUserAsync(long userId)
            {
                Cleared.Add(userId);
                return Task.CompletedTask;
            }

            public Task<AtUser?> GetUserAsync(long userId)
                => Task.FromResult(Operator is not null && Operator.Id == userId ? Operator : null);

            public Task<AtUserRole?> GetRoleAsync(long roleId)
                => Task.FromResult(Role is not null && Role.Id == roleId ? Role : null);

            public Task<List<long>> ListUserIdsByRoleAsync(long roleId)
                => Task.FromResult(roleId == Role?.Id ? Holders.ToList() : []);

            public Task<List<AtUserRoleApp>> ListRoleAppsAsync(IReadOnlyList<long> roleIds)
                => Task.FromResult(Grants.Where(row => roleIds.Contains(row.RoleId)).ToList());

            public Task ReplaceRoleAppsAsync(long roleId, IReadOnlyList<AtUserRoleApp> relations)
            {
                Grants.RemoveAll(row => row.RoleId == roleId);
                foreach (var row in relations)
                {
                    row.RoleId = roleId;
                    Grants.Add(row);
                }

                return Task.CompletedTask;
            }

            public Task<bool> AddUserAsync(AtUser user) => throw new NotSupportedException();
            public Task<bool> UpdateUserAsync(AtUser user) => throw new NotSupportedException();
            public Task<bool> DeleteUserAsync(long userId) => throw new NotSupportedException();
            public Task<bool> SoftDeleteUserAsync(long userId) => throw new NotSupportedException();
            public Task<AtUser?> GetUserByPhoneAsync(string phone, EmUserType userType, long subjectId) => throw new NotSupportedException();
            public Task<PagedList<AtUser>> GetUserPagedListAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<UserBucket?> GetUserBucketAsync(long userId) => throw new NotSupportedException();
            public Task<List<AtUserRole>> GetUserRolesAsync(long userId) => throw new NotSupportedException();
            public Task<bool> AddRoleAsync(AtUserRole role) => throw new NotSupportedException();
            public Task<bool> UpdateRoleAsync(AtUserRole role) => throw new NotSupportedException();
            public Task<bool> DeleteRoleAsync(long roleId) => throw new NotSupportedException();
            public Task<bool> SoftDeleteRoleAsync(long roleId) => throw new NotSupportedException();
            public Task<PagedList<AtUserRole>> GetRolePagedListAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<AtUser?> FindByNameAsync(EmUserType userType, string name) => throw new NotSupportedException();
            public Task<AtUserRole?> FindRoleByCodeAsync(EmUserType userType, string roleCode) => throw new NotSupportedException();
            public Task<List<AtUserRoleRelation>> ListRelationsByUsersAsync(IReadOnlyList<long> userIds) => throw new NotSupportedException();
            public Task ReplaceUserRolesAsync(long userId, IReadOnlyList<long> roleIds) => throw new NotSupportedException();
            public Task<bool> RoleInUseAsync(long roleId) => throw new NotSupportedException();
        }

        private sealed class AppCatalog : IClientAppRepository
        {
            public Task<List<AtClientApp>> ListAppsAsync() => Task.FromResult(new List<AtClientApp>
            {
                new() { Id = 1, Name = "门店端", AppKey = "shop" },
                new() { Id = 2, Name = "管理端", AppKey = "admin" }
            });

            public Task<bool> AddAppAsync(AtClientApp app) => throw new NotSupportedException();
            public Task<bool> UpdateAppAsync(AtClientApp app) => throw new NotSupportedException();
            public Task ForgetAppKeyAsync(string? appKey) => throw new NotSupportedException();
            public Task<bool> DeleteAppAsync(long appId) => throw new NotSupportedException();
            public Task<bool> SoftDeleteAppAsync(long appId) => throw new NotSupportedException();
            public Task<AtClientApp?> GetAppAsync(long appId) => throw new NotSupportedException();
            public Task<AtClientApp?> GetAppByAppKeyAsync(string appKey) => throw new NotSupportedException();
            public Task<PagedList<AtClientApp>> GetAppPagedListAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<PagedList<AtClientApp>> GetAppPageAsync(int pageIndex, int pageSize, string? keyword = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public Task<bool> AddVersionAsync(AtClientAppVersion version) => throw new NotSupportedException();
            public Task<bool> UpdateVersionAsync(AtClientAppVersion version) => throw new NotSupportedException();
            public Task<bool> DeleteVersionAsync(long versionId) => throw new NotSupportedException();
            public Task<bool> SoftDeleteVersionAsync(long versionId) => throw new NotSupportedException();
            public Task<AtClientAppVersion?> GetVersionAsync(long versionId) => throw new NotSupportedException();
            public Task<List<AtClientAppVersion>> GetVersionsByAppAsync(long clientAppId) => throw new NotSupportedException();
            public Task<PagedList<AtClientAppVersion>> GetPagedVersionListAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<bool> AddNoticeAsync(AtClientAppNotice notice) => throw new NotSupportedException();
            public Task<bool> UpdateNoticeAsync(AtClientAppNotice notice) => throw new NotSupportedException();
            public Task<bool> DeleteNoticeAsync(long noticeId) => throw new NotSupportedException();
            public Task<bool> SoftDeleteNoticeAsync(long noticeId) => throw new NotSupportedException();
            public Task<AtClientAppNotice?> GetNoticeAsync(long noticeId) => throw new NotSupportedException();
            public Task<List<AtClientAppNotice>> GetNoticesByAppAsync(long clientAppId) => throw new NotSupportedException();
            public Task<PagedList<AtClientAppNotice>> GetPagedNoticeListAsync(IApiPagedRequest request) => throw new NotSupportedException();
        }

        private sealed class MenuCatalog : IMenuRepository
        {
            public Task<List<AtMenu>> GetByAppAsync(long clientAppId) => Task.FromResult(clientAppId == 1
                ?
                [
                    new AtMenu { Id = 11, ClientAppId = 1, Title = "订单", BitIndex = 0, Sort = 1 },
                    new AtMenu { Id = 12, ClientAppId = 1, Title = "库存", BitIndex = 1, Sort = 2 }
                ]
                : new List<AtMenu>());

            public Task<List<AtMenu>> GetEnabledByAppAsync(long clientAppId) => throw new NotSupportedException();
            public Task<PagedList<AppMenuRow>> GetPagedAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<int> NextBitIndexAsync(long clientAppId) => throw new NotSupportedException();
            public Task<AtMenu?> GetAsync(long id) => throw new NotSupportedException();
            public Task<long> AddAsync(AtMenu menu) => throw new NotSupportedException();
            public Task<bool> UpdateAsync(AtMenu menu) => throw new NotSupportedException();
            public Task<bool> SoftDeleteAsync(long id) => throw new NotSupportedException();
            public Task<bool> HasChildrenAsync(long parentId) => throw new NotSupportedException();
        }

        private sealed class ActionCatalog : IMenuActionRepository
        {
            public Task<List<AtMenuAction>> ListByMenuIdsAsync(IReadOnlyList<long> menuIds)
                => Task.FromResult(menuIds.Contains(11)
                    ? new List<AtMenuAction> { new() { Id = 21, MenuId = 11, Name = "新增", BitIndex = 0 } }
                    : []);

            public Task<AtMenuAction?> GetAsync(long id) => throw new NotSupportedException();
            public Task<int> NextBitIndexAsync(long clientAppId) => throw new NotSupportedException();
            public Task<long> AddAsync(AtMenuAction action) => throw new NotSupportedException();
            public Task<bool> UpdateAsync(AtMenuAction action) => throw new NotSupportedException();
            public Task<bool> SoftDeleteAsync(long id) => throw new NotSupportedException();
            public Task<bool> SoftDeleteByMenuAsync(long menuId) => throw new NotSupportedException();
        }

        private sealed class MenuStub : IMenuService
        {
            public Task<VivApiResult> GetRouteTreeAsync() => throw new NotSupportedException();
            public Task<VivApiResult> GetAdminPageAsync(AppMenuPageRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> GetMenuOptionsAsync(ApiIdRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> GetPermissionTreeAsync(ApiIdRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> SaveForAppAsync(SaveAppMenuRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> DeleteForAppAsync(DeleteAppMenuRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> SaveActionForAppAsync(SaveAppMenuActionRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> DeleteActionForAppAsync(DeleteAppMenuActionRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> SaveSubPageForAppAsync(SaveAppMenuSubPageRequest request) => throw new NotSupportedException();
            public Task<VivApiResult> DeleteSubPageForAppAsync(DeleteAppMenuSubPageRequest request) => throw new NotSupportedException();
        }
    }
}
