using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Vo.App;
using Viv.Apex.Core.IRepository;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Access;
using Viv.Contracts.Attributes;
using Viv.Contracts.Interface;
using Viv.Delusion.Generic;
using Viv.Delusion.Magic;
using Viv.Elysia.Request;
using Viv.Engine;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    public class ClientAppService : IClientAppService
    {
        private readonly IVivContext _context;
        private readonly IUserRepository _userRepository;
        private readonly IClientAppRepository _clientAppRepository;

        public ClientAppService(IVivContext context, IUserRepository userRepository, IClientAppRepository clientAppRepository)
        {
            _context = context;
            _userRepository = userRepository;
            _clientAppRepository = clientAppRepository;
        }

        public async Task<VivApiResult> GetPageAsync(AppPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            var paged = await _clientAppRepository.GetAppPagedListAsync(request);

            var rows = new PagedList<ClientAppListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(ClientAppListItem.From).ToList()
            };

            return VivApiResult<PagedList<ClientAppListItem>>.Success(rows);
        }

        public async Task<VivApiResult> GetAppAsync(ApiIdRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            var app = await _clientAppRepository.GetAppAsync(request.Id);
            if (app is null)
                return VivApiResult.Failed("客户端不存在");

            return VivApiResult<ClientAppListItem>.Success(ClientAppListItem.From(app));
        }

        //[VivDistributedLock("app")]
        public async Task<VivApiResult> SaveAsync(SaveAppRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            var name = request.Name.Trim();
            var appKey = request.AppKey.Trim();

            var occupied = await _clientAppRepository.GetAppByAppKeyAsync(appKey);
            if (occupied is not null && occupied.Id != request.Id)
                return VivApiResult.Failed("AppKey 已被使用");

            if (request.Id <= 0)
            {
                var created = new AtClientApp
                {
                    Id = IdMagic.NextId(),
                    Name = name,
                    AppKey = appKey,
                    AppSecret = Guid.NewGuid().ToString("N"),
                    Platform = request.Platform,
                    ClientStack = request.ClientStack,
                    Source = request.Source,
                    Status = request.Status,
                    PackageName = BlankToNull(request.PackageName),
                    BundleId = BlankToNull(request.BundleId),
                    Remark = BlankToNull(request.Remark)
                };
                await _clientAppRepository.AddAppAsync(created);
                return VivApiResult<SaveAppOutput>.Success(new SaveAppOutput
                {
                    Id = created.Id,
                    AppSecret = created.AppSecret
                });
            }

            var existing = await _clientAppRepository.GetAppAsync(request.Id);
            if (existing is null)
                return VivApiResult.Failed("应用不存在");

            var previousKey = existing.AppKey;
            existing.Name = name;
            existing.AppKey = appKey;
            existing.Platform = request.Platform;
            existing.ClientStack = request.ClientStack;
            existing.Source = request.Source;
            existing.Status = request.Status;
            existing.PackageName = BlankToNull(request.PackageName);
            existing.BundleId = BlankToNull(request.BundleId);
            existing.Remark = BlankToNull(request.Remark);
            await _clientAppRepository.UpdateAppAsync(existing);
            if (!string.Equals(previousKey, appKey, StringComparison.Ordinal))
                await _clientAppRepository.ForgetAppKeyAsync(previousKey);

            return VivApiResult<SaveAppOutput>.Success(new SaveAppOutput { Id = existing.Id });
        }

        public async Task<VivApiResult> GetVersionPageAsync(AppVersionPageRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            if (await _clientAppRepository.GetAppAsync(request.ClientAppId) is null)
                return VivApiResult.Failed("应用不存在");

            var paged = await _clientAppRepository.GetPagedVersionListAsync(request);
            var rows = new PagedList<AppVersionListItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(version => new AppVersionListItem
                {
                    Id = version.Id,
                    ClientAppId = version.ClientAppId,
                    VersionCode = version.VersionCode,
                    Version = version.Version ?? string.Empty,
                    UpdateRemark = version.UpdateRemark,
                    DownloadUrl = version.DownloadUrl,
                    UpdateType = version.UpdateType,
                    Status = version.Status
                }).ToList()
            };

            return VivApiResult<PagedList<AppVersionListItem>>.Success(rows);
        }

        public async Task<VivApiResult> SaveVersionAsync(SaveAppVersionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            if (await _clientAppRepository.GetAppAsync(request.ClientAppId) is null)
                return VivApiResult.Failed("应用不存在");

            var versionName = request.Version.Trim();

            var siblings = await _clientAppRepository.GetVersionsByAppAsync(request.ClientAppId);
            if (siblings.Any(x => x.Id != request.Id && x.VersionCode == request.VersionCode))
                return VivApiResult.Failed("数字版本号已被使用");
            if (siblings.Any(x => x.Id != request.Id && string.Equals(x.Version, versionName, StringComparison.Ordinal)))
                return VivApiResult.Failed("展示版本号已被使用");

            if (request.Id <= 0)
            {
                var created = new AtClientAppVersion
                {
                    Id = IdMagic.NextId(),
                    ClientAppId = request.ClientAppId,
                    VersionCode = request.VersionCode,
                    Version = versionName,
                    UpdateRemark = BlankToNull(request.UpdateRemark),
                    DownloadUrl = BlankToNull(request.DownloadUrl),
                    UpdateType = request.UpdateType,
                    Status = request.Status
                };
                await _clientAppRepository.AddVersionAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _clientAppRepository.GetVersionAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("版本不存在");

            existing.VersionCode = request.VersionCode;
            existing.Version = versionName;
            existing.UpdateRemark = BlankToNull(request.UpdateRemark);
            existing.DownloadUrl = BlankToNull(request.DownloadUrl);
            existing.UpdateType = request.UpdateType;
            existing.Status = request.Status;
            await _clientAppRepository.UpdateVersionAsync(existing);
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteVersionAsync(DeleteAppVersionRequest request)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _userRepository);
            if (denied is not null) return denied;

            var existing = await _clientAppRepository.GetVersionAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("版本不存在");
            if (existing.Status == ReleasedStatus)
                return VivApiResult.Failed("全量上线的版本请先下线");

            await _clientAppRepository.SoftDeleteVersionAsync(existing.Id);
            return VivApiResult.Success();
        }

        private const int ReleasedStatus = 2;

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
