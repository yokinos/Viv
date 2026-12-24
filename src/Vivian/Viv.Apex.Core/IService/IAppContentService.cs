using Viv.Apex.Core.Entity.Dto.App;
using Viv.Engine.Abstractions;

namespace Viv.Apex.Core.IService
{
    public interface IAppContentService
    {
        Task<VivApiResult> GetSettingPageAsync(AppSettingPageRequest request);
        Task<VivApiResult> SaveSettingAsync(SaveAppSettingRequest request);
        Task<VivApiResult> DeleteSettingAsync(DeleteAppContentRequest request);

        Task<VivApiResult> GetNoticePageAsync(AppNoticePageRequest request);
        Task<VivApiResult> SaveNoticeAsync(SaveAppNoticeRequest request);
        Task<VivApiResult> DeleteNoticeAsync(DeleteAppContentRequest request);

        Task<VivApiResult> GetCarouselPageAsync(AppCarouselPageRequest request);
        Task<VivApiResult> SaveCarouselAsync(SaveAppCarouselRequest request);
        Task<VivApiResult> DeleteCarouselAsync(DeleteAppContentRequest request);

        Task<VivApiResult> GetArticlePageAsync(AppArticlePageRequest request);
        Task<VivApiResult> SaveArticleAsync(SaveAppArticleRequest request);
        Task<VivApiResult> DeleteArticleAsync(DeleteAppContentRequest request);
    }
}
