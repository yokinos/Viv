using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Viv.Apex.Core;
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

        /// <summary>
        /// 指定应用的配置分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppSettingListItem>), StatusCodes.Status200OK)]
        [HttpPost("getSettingPage")]
        [VivRequirePermission(Permissions.App.Setting)]
        public async Task<IActionResult> GetSettingPageAsync(AppSettingPageRequest request)
        {
            return await _content.GetSettingPageAsync(request);
        }

        /// <summary>
        /// 新增或更新应用配置：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveSetting")]
        [VivRequirePermission(Permissions.App.Setting)]
        public async Task<IActionResult> SaveSettingAsync(SaveAppSettingRequest request)
        {
            return await _content.SaveSettingAsync(request);
        }

        /// <summary>
        /// 删除应用配置
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteSetting")]
        [VivRequirePermission(Permissions.App.Setting)]
        public async Task<IActionResult> DeleteSettingAsync(DeleteAppContentRequest request)
        {
            return await _content.DeleteSettingAsync(request);
        }

        /// <summary>
        /// 指定应用的公告分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppNoticeListItem>), StatusCodes.Status200OK)]
        [HttpPost("getNoticePage")]
        [VivRequirePermission(Permissions.App.Notice)]
        public async Task<IActionResult> GetNoticePageAsync(AppNoticePageRequest request)
        {
            return await _content.GetNoticePageAsync(request);
        }

        /// <summary>
        /// 新增或更新公告：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveNotice")]
        [VivRequirePermission(Permissions.App.Notice)]
        public async Task<IActionResult> SaveNoticeAsync(SaveAppNoticeRequest request)
        {
            return await _content.SaveNoticeAsync(request);
        }

        /// <summary>
        /// 删除公告
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteNotice")]
        [VivRequirePermission(Permissions.App.Notice)]
        public async Task<IActionResult> DeleteNoticeAsync(DeleteAppContentRequest request)
        {
            return await _content.DeleteNoticeAsync(request);
        }

        /// <summary>
        /// 指定应用的轮播分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppCarouselListItem>), StatusCodes.Status200OK)]
        [HttpPost("getCarouselPage")]
        [VivRequirePermission(Permissions.App.Carousel)]
        public async Task<IActionResult> GetCarouselPageAsync(AppCarouselPageRequest request)
        {
            return await _content.GetCarouselPageAsync(request);
        }

        /// <summary>
        /// 新增或更新轮播：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveCarousel")]
        [VivRequirePermission(Permissions.App.Carousel)]
        public async Task<IActionResult> SaveCarouselAsync(SaveAppCarouselRequest request)
        {
            return await _content.SaveCarouselAsync(request);
        }

        /// <summary>
        /// 删除轮播
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteCarousel")]
        [VivRequirePermission(Permissions.App.Carousel)]
        public async Task<IActionResult> DeleteCarouselAsync(DeleteAppContentRequest request)
        {
            return await _content.DeleteCarouselAsync(request);
        }

        /// <summary>
        /// 指定应用的文章分页
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(PagedList<AppArticleListItem>), StatusCodes.Status200OK)]
        [HttpPost("getArticlePage")]
        [VivRequirePermission(Permissions.App.Article)]
        public async Task<IActionResult> GetArticlePageAsync(AppArticlePageRequest request)
        {
            return await _content.GetArticlePageAsync(request);
        }

        /// <summary>
        /// 新增或更新文章：Id 为 0 是新增
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [ProducesResponseType(typeof(long), StatusCodes.Status200OK)]
        [HttpPost("saveArticle")]
        [VivRequirePermission(Permissions.App.Article)]
        public async Task<IActionResult> SaveArticleAsync(SaveAppArticleRequest request)
        {
            return await _content.SaveArticleAsync(request);
        }

        /// <summary>
        /// 删除文章：会连带移除其在所有应用下的挂载
        /// </summary>
        /// <param name="request"></param>
        /// <returns></returns>
        [HttpPost("deleteArticle")]
        [VivRequirePermission(Permissions.App.Article)]
        public async Task<IActionResult> DeleteArticleAsync(DeleteAppContentRequest request)
        {
            return await _content.DeleteArticleAsync(request);
        }
    }
}
