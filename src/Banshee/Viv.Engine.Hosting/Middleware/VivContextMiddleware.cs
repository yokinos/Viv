using Microsoft.AspNetCore.Http;
using System;
using System.Text;
using System.Threading.Tasks;
using Viv.Contracts;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Models;
using Viv.Delusion.Extension;
using Viv.Delusion.Magic;
using Viv.Engine.Abstractions;
using Viv.Engine.Http;

namespace Viv.Engine.Hosting.Middleware
{
    /// <summary>
    /// [中间件] Viv 上下文中间件
    /// </summary>
    public class VivContextMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IVivContextProvider _contextProvider;

        public VivContextMiddleware(RequestDelegate next, IVivContextProvider contextProvider)
        {
            _next = next;
            _contextProvider = contextProvider;
        }

        public async Task InvokeAsync(HttpContext context, IVivContext vivContext)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(vivContext);

            try
            {
                if (!_contextProvider.ShouldSkip(context))
                {
                    var model = await _contextProvider.GetContextAsync(context).ConfigureAwait(false);
                    if (model == null)
                    {
                        await context.SetApiResponseAsync(ApiResultCode.TokenEmpty);
                        return;
                    }

                    vivContext.SetSnapshot(model);
                }
                else
                {
                    context.Request.EnableBuffering();
                    string body = string.Empty;
                    if (context.Request.ContentLength > 0 && context.Request.ContentType?.Contains("application/json") == true)
                    {
                        var sr = new StreamReader(context.Request.Body);
                        body = await sr.ReadToEndAsync();
                        context.Request.Body.Position = 0;
                    }

                    var request = body.As<VivRequest>();
                    if (request != null)
                    {
                        vivContext.SetSnapshot(new VivContextContent()
                        {
                            AppId = request.AppId,
                            TraceId = context.TraceIdentifier
                        });
                    }
                }

                await _next(context).ConfigureAwait(false);
            }
            finally
            {
                vivContext.Clear();
            }
        }
    }
}