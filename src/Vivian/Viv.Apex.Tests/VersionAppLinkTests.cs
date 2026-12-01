using Viv.Apex.Core.Entity.CacheBucket;
using Viv.Apex.Core.Entity.Dto.Version;
using Viv.Apex.Core.Entity.Vo.Version;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.Service;
using Viv.Contracts.Interface;
using Viv.Contracts.Models;
using Viv.Delusion.Generic;
using Viv.Elysia.Interface;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Tests
{
    public class VersionAppLinkTests
    {
        [Fact]
        public async Task 保存版本时把菜单和动作折进关联掩码()
        {
            var versions = new VersionStore
            {
                Versions =
                [
                    new AtSystemVersion { Id = 5, Name = "基础", Code = "basic", Status = EmStatus.Enabled }
                ],
                Relations =
                [
                    new AtSystemVersionAppRelation { SystemVersionId = 5, ClientAppId = 2, MenuMask = "7", ButtonMask = "3" }
                ]
            };
            var service = Service(versions);

            var result = await service.SaveAsync(new SaveVersionRequest
            {
                Id = 5,
                Name = "基础版",
                Code = "basic",
                Status = EmStatus.Enabled,
                Apps = [new VersionAppInput { ClientAppId = 1, MenuIds = [12], ActionIds = [21] }]
            });

            Assert.Equal(200, result.Code);
            var row = Assert.Single(versions.Relations);
            Assert.Equal(5, row.SystemVersionId);
            Assert.Equal(1, row.ClientAppId);
            Assert.Equal("2", row.MenuMask);
            Assert.Equal("1", row.ButtonMask);
        }

        [Fact]
        public async Task 应用不存在时不改关联()
        {
            var versions = new VersionStore
            {
                Versions = [new AtSystemVersion { Id = 5, Name = "基础", Code = "basic" }],
                Relations = [new AtSystemVersionAppRelation { SystemVersionId = 5, ClientAppId = 1 }]
            };
            var service = Service(versions);

            var result = await service.SaveAsync(new SaveVersionRequest
            {
                Id = 5,
                Name = "基础",
                Code = "basic",
                Apps = [new VersionAppInput { ClientAppId = 9 }]
            });

            Assert.Equal("应用不存在", result.Message);
            Assert.Equal(1, Assert.Single(versions.Relations).ClientAppId);
        }

        [Fact]
        public async Task 分页带回当前绑定的应用()
        {
            var versions = new VersionStore
            {
                Versions = [new AtSystemVersion { Id = 5, Name = "基础", Code = "basic", Status = EmStatus.Enabled }],
                Relations =
                [
                    new AtSystemVersionAppRelation { SystemVersionId = 5, ClientAppId = 2 },
                    new AtSystemVersionAppRelation { SystemVersionId = 5, ClientAppId = 1, MenuMask = "1", ButtonMask = "1" }
                ]
            };
            var service = Service(versions);

            var result = await service.GetPageAsync(new VersionPageRequest());

            var page = Assert.IsType<PagedList<VersionListItem>>(Assert.IsType<VivApiResult<PagedList<VersionListItem>>>(result).Data);
            var item = Assert.Single(page.Items);
            Assert.Equal([1L, 2L], item.ClientAppIds);
            var shop = Assert.Single(item.Apps, app => app.ClientAppId == 1);
            Assert.Equal([11L], shop.MenuIds);
            Assert.Equal([21L], shop.ActionIds);
        }

        private static SystemVersionService Service(VersionStore versions)
            => new(new ContextProbe { UserId = 7 }, new UserGate(), versions, new AppCatalog(), new MenuCatalog(), new ActionCatalog());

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

        private sealed class UserGate : IUserRepository
        {
            public Task<AtUser?> GetUserAsync(long userId)
                => Task.FromResult<AtUser?>(new AtUser { Id = userId, Status = EmStatus.Enabled, IsSuperAdmin = true });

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
            public Task<AtUserRole?> GetRoleAsync(long roleId) => throw new NotSupportedException();
            public Task<PagedList<AtUserRole>> GetRolePagedListAsync(IApiPagedRequest request) => throw new NotSupportedException();
            public Task<AtUser?> FindByNameAsync(EmUserType userType, string name) => throw new NotSupportedException();
            public Task<AtUserRole?> FindRoleByCodeAsync(EmUserType userType, string roleCode) => throw new NotSupportedException();
            public Task<List<AtUserRoleRelation>> ListRelationsByUsersAsync(IReadOnlyList<long> userIds) => throw new NotSupportedException();
            public Task ReplaceUserRolesAsync(long userId, IReadOnlyList<long> roleIds) => throw new NotSupportedException();
            public Task<bool> RoleInUseAsync(long roleId) => throw new NotSupportedException();
            public Task<List<long>> ListUserIdsByRoleAsync(long roleId) => throw new NotSupportedException();
            public Task<List<AtUserRoleApp>> ListRoleAppsAsync(IReadOnlyList<long> roleIds) => throw new NotSupportedException();
            public Task ReplaceRoleAppsAsync(long roleId, IReadOnlyList<AtUserRoleApp> relations) => throw new NotSupportedException();
        }

        private sealed class VersionStore : ISystemVersionRepository
        {
            public List<AtSystemVersion> Versions { get; init; } = [];
            public List<AtSystemVersionAppRelation> Relations { get; init; } = [];

            public Task<PagedList<AtSystemVersion>> GetPagedListAsync(IApiPagedRequest request)
                => Task.FromResult(new PagedList<AtSystemVersion>(1, 20) { TotalCount = Versions.Count, Items = Versions.ToList() });

            public Task<AtSystemVersion?> GetAsync(long id)
                => Task.FromResult(Versions.FirstOrDefault(version => version.Id == id));

            public Task<AtSystemVersion?> FindByCodeAsync(string code)
                => Task.FromResult(Versions.FirstOrDefault(version => version.Code == code));

            public Task<bool> AddAsync(AtSystemVersion version)
            {
                Versions.Add(version);
                return Task.FromResult(true);
            }

            public Task<bool> UpdateAsync(AtSystemVersion version) => Task.FromResult(true);

            public Task<List<AtSystemVersionAppRelation>> ListRelationsAsync(IReadOnlyList<long> versionIds)
                => Task.FromResult(Relations.Where(row => versionIds.Contains(row.SystemVersionId)).ToList());

            public Task ReplaceRelationsAsync(long versionId, IReadOnlyList<AtSystemVersionAppRelation> relations)
            {
                Relations.RemoveAll(row => row.SystemVersionId == versionId);
                foreach (var row in relations)
                {
                    row.SystemVersionId = versionId;
                    Relations.Add(row);
                }

                return Task.CompletedTask;
            }
        }

        private sealed class AppCatalog : IClientAppRepository
        {
            public Task<List<AtClientApp>> ListAppsAsync() => Task.FromResult(new List<AtClientApp>
            {
                new() { Id = 1, Name = "门店端" },
                new() { Id = 2, Name = "管理端" }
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
                ? new List<AtMenu>
                {
                    new() { Id = 11, ClientAppId = 1, MenuCode = "order", BitIndex = 0, Sort = 1 },
                    new() { Id = 12, ClientAppId = 1, MenuCode = "stock", BitIndex = 1, Sort = 2 }
                }
                : []);

            public Task<List<AtMenu>> GetEnabledByAppAsync(long clientAppId) => throw new NotSupportedException();
            public Task<PagedList<Viv.Apex.Core.Entity.Vo.App.AppMenuRow>> GetPagedAsync(IApiPagedRequest request) => throw new NotSupportedException();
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
                    ? new List<AtMenuAction> { new() { Id = 21, MenuId = 11, ActionCode = "order:add", BitIndex = 0, Sort = 1 } }
                    : []);

            public Task<AtMenuAction?> GetAsync(long id) => throw new NotSupportedException();
            public Task<int> NextBitIndexAsync(long clientAppId) => throw new NotSupportedException();
            public Task<long> AddAsync(AtMenuAction action) => throw new NotSupportedException();
            public Task<bool> UpdateAsync(AtMenuAction action) => throw new NotSupportedException();
            public Task<bool> SoftDeleteAsync(long id) => throw new NotSupportedException();
            public Task<bool> SoftDeleteByMenuAsync(long menuId) => throw new NotSupportedException();
        }
    }
}
