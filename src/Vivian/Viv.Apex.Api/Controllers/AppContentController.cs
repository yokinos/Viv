using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core.Entity.Dto.App;
using Viv.Apex.Core.Entity.Vo.App;
using Viv.Apex.Core.IService;
using Viv.Delusion.Generic;
using Viv.Elysia.Attributes;
using Viv.Entity.Enums;

namespace Viv.Apex.Api.Controllers
{
    /// <summary>应用下的配置、公告、轮播和文章。文章可以挂多个应用，从其中一个入口删除会删整篇。</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [VivRequireUserType(EmUserType.Master)]
    public class AppContentController : ControllerBase
    {
        private readonly IAppContentService _content;

        public AppContentController(IAppContentService content)
        {
            _content = content;
        }

        [ProducesResponseType(typeof(PagedList<AppSettingListItem>), StatusCodes.Status200OK)]
        [HttpPost("getSettingPage")]
        public async Task<IActionResult> GetSettingPageAsync(AppSettingPageRequest request)
            => await _content.GetSettingPageAsync(request);

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveSetting")]
        public async Task<IActionResult> SaveSettingAsync(SaveAppSettingRequest request)
            => await _content.SaveSettingAsync(request);

        [HttpPost("deleteSetting")]
        public async Task<IActionResult> DeleteSettingAsync(DeleteAppContentRequest request)
            => await _content.DeleteSettingAsync(request);

        [ProducesResponseType(typeof(PagedList<AppNoticeListItem>), StatusCodes.Status200OK)]
        [HttpPost("getNoticePage")]
        public async Task<IActionResult> GetNoticePageAsync(AppNoticePageRequest request)
            => await _content.GetNoticePageAsync(request);

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveNotice")]
        public async Task<IActionResult> SaveNoticeAsync(SaveAppNoticeRequest request)
            => await _content.SaveNoticeAsync(request);

        [HttpPost("deleteNotice")]
        public async Task<IActionResult> DeleteNoticeAsync(DeleteAppContentRequest request)
            => await _content.DeleteNoticeAsync(request);

        [ProducesResponseType(typeof(PagedList<AppCarouselListItem>), StatusCodes.Status200OK)]
        [HttpPost("getCarouselPage")]
        public async Task<IActionResult> GetCarouselPageAsync(AppCarouselPageRequest request)
            => await _content.GetCarouselPageAsync(request);

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveCarousel")]
        public async Task<IActionResult> SaveCarouselAsync(SaveAppCarouselRequest request)
            => await _content.SaveCarouselAsync(request);

        [HttpPost("deleteCarousel")]
        public async Task<IActionResult> DeleteCarouselAsync(DeleteAppContentRequest request)
            => await _content.DeleteCarouselAsync(request);

        [ProducesResponseType(typeof(PagedList<AppArticleListItem>), StatusCodes.Status200OK)]
        [HttpPost("getArticlePage")]
        public async Task<IActionResult> GetArticlePageAsync(AppArticlePageRequest request)
            => await _content.GetArticlePageAsync(request);

        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveArticle")]
        public async Task<IActionResult> SaveArticleAsync(SaveAppArticleRequest request)
            => await _content.SaveArticleAsync(request);

        [HttpPost("deleteArticle")]
        public async Task<IActionResult> DeleteArticleAsync(DeleteAppContentRequest request)
            => await _content.DeleteArticleAsync(request);
    }
}
