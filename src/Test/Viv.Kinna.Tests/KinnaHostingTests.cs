using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Viv.Fakes;
using Viv.Kinna.Connections;
using Viv.Kinna.Extensions;
using Viv.Kinna.Options;
using Viv.Kinna.SignalR;
using Viv.Kinna.WebSockets;
using Viv.Log;

namespace Viv.Kinna.Tests
{
    /// <summary>
    /// <c>MapKinnaHubs()</c>：按 <see cref="IKinnaHubCatalog"/> 里实际 AddKinna 过的 Hub 统一挂端点，
    /// 不依赖宿主手写每个 Hub 的 MapKinnaHub / MapKinnaWebSocket。
    /// </summary>
    public class KinnaHostingTests
    {
        private static async Task<WebApplication> BuildAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<ILoggerContract, RecordingLogger>();

            builder.Services.AddKinna<TestHub>(options =>
            {
                options.HubPath = "/hubs/chat";
                options.WebSocketPath = "/ws/chat";
            });
            builder.Services.AddKinnaSignalR<TestHub>();
            builder.Services.AddKinnaWebSockets<TestHub>();

            builder.Services.AddKinna<KinnaHostingTestHub>(options =>
            {
                options.HubPath = "/hubs/line";
                options.WebSocketPath = "/ws/line";
            });
            builder.Services.AddKinnaSignalR<KinnaHostingTestHub>();
            builder.Services.AddKinnaWebSockets<KinnaHostingTestHub>();

            var app = builder.Build();
            app.MapKinnaHubs();
            return app;
        }

        [Fact]
        public async Task 目录列出所有AddKinna注册过的Hub()
        {
            await using var app = await BuildAsync();

            var catalog = app.Services.GetRequiredService<IKinnaHubCatalog>();

            Assert.Contains(typeof(TestHub), catalog.HubTypes);
            Assert.Contains(typeof(KinnaHostingTestHub), catalog.HubTypes);
            Assert.Equal(2, catalog.HubTypes.Count);
        }

        [Fact]
        public async Task MapKinnaHubs_映射每个Hub的SignalR和原生WebSocket端点()
        {
            await using var app = await BuildAsync();

            var routes = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(endpoint => endpoint.RoutePattern.RawText)
                .ToList();

            Assert.Contains("/hubs/chat", routes);
            Assert.Contains("/ws/chat", routes);
            Assert.Contains("/hubs/line", routes);
            Assert.Contains("/ws/line", routes);
        }
    }

    public sealed class KinnaHostingTestHub : Hub
    {
    }
}
