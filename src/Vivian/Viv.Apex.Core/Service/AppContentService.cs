using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Vo.App;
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
    public class AppContentService : IAppContentService
    {
        private readonly IVivContext _context;
        private readonly IUserRepository _users;
        private readonly IClientAppRepository _apps;
        private readonly IClientAppSettingRepository _settings;
        private readonly IClientAppCarouselRepository _carousels;
        private readonly IClientAppArticleRepository _articles;

        public AppContentService(
            IVivContext context,
            IUserRepository users,
            IClientAppRepository apps,
            IClientAppSettingRepository settings,
            IClientAppCarouselRepository carousels,
            IClientAppArticleRepository articles)
        {
            _context = context;
            _users = users;
            _apps = apps;
            _settings = settings;
            _carousels = carousels;
            _articles = articles;
        }

        public async Task<VivApiResult> GetSettingPageAsync(AppSettingPageRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var paged = await _settings.GetSettingPagedListAsync(request);
            return Page(paged, row => new AppSettingListItem
            {
                Id = row.Id,
                ClientAppId = row.ClientAppId,
                GroupId = row.GroupId,
                ConfigKey = row.ConfigKey ?? string.Empty,
                ConfigValue = row.ConfigValue,
                Name = row.Name ?? string.Empty,
                Remark = row.Remark,
                Status = row.Status
            });
        }

        public async Task<VivApiResult> SaveSettingAsync(SaveAppSettingRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var key = request.ConfigKey.Trim();
            var name = request.Name.Trim();

            var rows = await _settings.GetSettingsByAppAsync(request.ClientAppId);
            if (rows.Any(x => x.Id != request.Id && string.Equals(x.ConfigKey, key, StringComparison.Ordinal)))
                return VivApiResult.Failed("配置键已被使用");

            if (request.Id <= 0)
            {
                var created = new AtClientAppSetting
                {
                    Id = IdMagic.NextId(),
                    ClientAppId = request.ClientAppId,
                    GroupId = request.GroupId,
                    ConfigKey = key,
                    ConfigValue = BlankToNull(request.ConfigValue),
                    Name = name,
                    Remark = BlankToNull(request.Remark),
                    Status = request.Status
                };
                await _settings.AddSettingAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = rows.FirstOrDefault(x => x.Id == request.Id);
            if (existing is null)
                return VivApiResult.Failed("配置不存在");

            var oldKey = existing.ConfigKey;
            existing.GroupId = request.GroupId;
            existing.ConfigKey = key;
            existing.ConfigValue = BlankToNull(request.ConfigValue);
            existing.Name = name;
            existing.Remark = BlankToNull(request.Remark);
            existing.Status = request.Status;
            await _settings.UpdateSettingAsync(existing);
            if (!string.IsNullOrEmpty(oldKey) && !string.Equals(oldKey, key, StringComparison.Ordinal))
                await _settings.ForgetAsync(existing.ClientAppId, oldKey);

            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteSettingAsync(DeleteAppContentRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var row = (await _settings.GetSettingsByAppAsync(request.ClientAppId)).FirstOrDefault(x => x.Id == request.Id);
            if (row?.ConfigKey is null)
                return VivApiResult.Failed("配置不存在");

            await _settings.SoftDeleteSettingAsync(row.ClientAppId, row.ConfigKey);
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetNoticePageAsync(AppNoticePageRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var paged = await _apps.GetPagedNoticeListAsync(request);
            return Page(paged, row => new AppNoticeListItem
            {
                Id = row.Id,
                ClientAppId = row.ClientAppId,
                BindType = row.BindType,
                BindIds = row.BindIds,
                Title = row.Title ?? string.Empty,
                Content = row.Content,
                CoverUrl = row.CoverUrl,
                IsPopup = row.IsPopup,
                IsTop = row.IsTop,
                StartTime = row.StartTime,
                EndTime = row.EndTime,
                Status = row.Status
            });
        }

        public async Task<VivApiResult> SaveNoticeAsync(SaveAppNoticeRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var title = request.Title.Trim();
            var bindIds = SaveAppNoticeRequest.CanonicalBindIds(request.BindType, request.BindIds)!;

            if (request.Id <= 0)
            {
                var created = new AtClientAppNotice
                {
                    Id = IdMagic.NextId(),
                    ClientAppId = request.ClientAppId,
                    BindType = request.BindType,
                    BindIds = bindIds,
                    Title = title,
                    Content = BlankToNull(request.Content),
                    CoverUrl = BlankToNull(request.CoverUrl),
                    IsPopup = request.IsPopup,
                    IsTop = request.IsTop,
                    StartTime = request.StartTime,
                    EndTime = request.EndTime,
                    Status = request.Status
                };
                await _apps.AddNoticeAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _apps.GetNoticeAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("公告不存在");

            existing.BindType = request.BindType;
            existing.BindIds = bindIds;
            existing.Title = title;
            existing.Content = BlankToNull(request.Content);
            existing.CoverUrl = BlankToNull(request.CoverUrl);
            existing.IsPopup = request.IsPopup;
            existing.IsTop = request.IsTop;
            existing.StartTime = request.StartTime;
            existing.EndTime = request.EndTime;
            existing.Status = request.Status;
            await _apps.UpdateNoticeAsync(existing);
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteNoticeAsync(DeleteAppContentRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var existing = await _apps.GetNoticeAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("公告不存在");

            await _apps.SoftDeleteNoticeAsync(existing.Id);
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetCarouselPageAsync(AppCarouselPageRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var paged = await _carousels.GetPagedListAsync(request);
            return Page(paged, row => new AppCarouselListItem
            {
                Id = row.Id,
                ClientAppId = row.ClientAppId,
                Title = row.Title ?? string.Empty,
                ImageUrl = row.ImageUrl ?? string.Empty,
                Position = row.Position ?? 0,
                JumpType = row.JumpType,
                JumpId = row.JumpId,
                StartTime = row.StartTime,
                EndTime = row.EndTime,
                Sort = row.Sort,
                Status = row.Status,
                Remark = row.Remark
            });
        }

        public async Task<VivApiResult> SaveCarouselAsync(SaveAppCarouselRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var title = request.Title.Trim();
            var image = request.ImageUrl.Trim();

            var rows = await _carousels.GetCarouselsByAppAsync(request.ClientAppId);
            if (rows.Any(x => x.Id != request.Id && x.Position == request.Position))
                return VivApiResult.Failed("这个位置已经有轮播");

            if (request.Id <= 0)
            {
                var created = new AtClientAppCarousel
                {
                    Id = IdMagic.NextId(),
                    ClientAppId = request.ClientAppId,
                    Title = title,
                    ImageUrl = image,
                    Position = request.Position,
                    JumpType = request.JumpType,
                    JumpId = BlankToNull(request.JumpId),
                    StartTime = request.StartTime,
                    EndTime = request.EndTime,
                    Sort = request.Sort,
                    Status = request.Status,
                    Remark = BlankToNull(request.Remark)
                };
                await _carousels.AddAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _carousels.GetByIdAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("轮播不存在");

            var oldPosition = existing.Position;
            existing.Title = title;
            existing.ImageUrl = image;
            existing.Position = request.Position;
            existing.JumpType = request.JumpType;
            existing.JumpId = BlankToNull(request.JumpId);
            existing.StartTime = request.StartTime;
            existing.EndTime = request.EndTime;
            existing.Sort = request.Sort;
            existing.Status = request.Status;
            existing.Remark = BlankToNull(request.Remark);
            await _carousels.UpdateAsync(existing);
            if (oldPosition is byte previous && previous != request.Position)
                await _carousels.ForgetAsync(existing.ClientAppId, previous);

            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteCarouselAsync(DeleteAppContentRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var existing = await _carousels.GetByIdAsync(request.Id);
            if (existing is null || existing.ClientAppId != request.ClientAppId)
                return VivApiResult.Failed("轮播不存在");

            await _carousels.SoftDeleteByIdAsync(existing.Id);
            return VivApiResult.Success();
        }

        public async Task<VivApiResult> GetArticlePageAsync(AppArticlePageRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var paged = await _articles.GetPagedListAsync(request);
            return Page(paged, row => new AppArticleListItem
            {
                Id = row.Id,
                ClientAppIds = row.ClientAppIds ?? string.Empty,
                Title = row.Title ?? string.Empty,
                Content = row.Content,
                Remark = row.Remark,
                Status = row.Status
            });
        }

        public async Task<VivApiResult> SaveArticleAsync(SaveAppArticleRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var title = request.Title.Trim();
            var ids = SaveAppArticleRequest.CanonicalAppIds(request.ClientAppIds, request.ClientAppId)!;
            var known = (await _apps.ListAppsAsync()).Select(x => x.Id).ToHashSet();
            if (ids.Split(',').Select(long.Parse).Any(id => !known.Contains(id)))
                return VivApiResult.Failed("应用不存在");

            if (request.Id <= 0)
            {
                var created = new AtClientAppArticle
                {
                    Id = IdMagic.NextId(),
                    ClientAppIds = ids,
                    Title = title,
                    Content = BlankToNull(request.Content),
                    Remark = BlankToNull(request.Remark),
                    Status = request.Status
                };
                await _articles.AddAsync(created);
                return VivApiResult<long>.Success(created.Id);
            }

            var existing = await _articles.GetAsync(request.Id);
            if (existing is null || !ContainsId(existing.ClientAppIds, request.ClientAppId))
                return VivApiResult.Failed("文章不存在");

            existing.ClientAppIds = ids;
            existing.Title = title;
            existing.Content = BlankToNull(request.Content);
            existing.Remark = BlankToNull(request.Remark);
            existing.Status = request.Status;
            await _articles.UpdateAsync(existing);
            return VivApiResult<long>.Success(existing.Id);
        }

        public async Task<VivApiResult> DeleteArticleAsync(DeleteAppContentRequest request)
        {
            var denied = await Gate(request.ClientAppId);
            if (denied is not null) return denied;

            var existing = await _articles.GetAsync(request.Id);
            if (existing is null || !ContainsId(existing.ClientAppIds, request.ClientAppId))
                return VivApiResult.Failed("文章不存在");

            await _articles.SoftDeleteAsync(existing.Id);
            return VivApiResult.Success();
        }

        private async Task<VivApiResult?> Gate(long clientAppId)
        {
            var denied = await SuperAdminGate.DenyAsync(_context, _users);
            if (denied is not null) return denied;
            if (await _apps.GetAppAsync(clientAppId) is null)
                return VivApiResult.Failed("应用不存在");
            return null;
        }

        private static bool ContainsId(string? csv, long id)
        {
            var token = id.ToString();
            return (csv ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains(token);
        }

        private static VivApiResult Page<TSource, TItem>(PagedList<TSource> paged, Func<TSource, TItem> map)
        {
            var rows = new PagedList<TItem>(paged.PageIndex, paged.PageSize)
            {
                TotalCount = paged.TotalCount,
                TotalPages = paged.TotalPages,
                IsHaveFrontPage = paged.IsHaveFrontPage,
                IsHaveNextPage = paged.IsHaveNextPage,
                Items = paged.Items.Select(map).ToList()
            };
            return VivApiResult<PagedList<TItem>>.Success(rows);
        }

        private static string? BlankToNull(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
