using System.Reflection;
using Viv.Kinna.Options;

namespace Viv.Kinna.Hosting
{
    /// <summary>
    /// 程序集级装配选项：<c>AddKinnaFromAssembly&lt;TMarker&gt;()</c> 扫描装配类型所在程序集，
    /// 为扫到的每个 Hub 装配核心运行时 + SignalR + 原生 WebSocket + 推送器，
    /// 并把这里的端口实现（开放泛型）按 Hub 闭合后统一注册。
    /// </summary>
    public sealed class KinnaAssemblyOptions
    {
        /// <summary>
        /// 身份解析端口的开放泛型实现（如 <c>typeof(HertaIdentityResolver&lt;&gt;)</c>）。
        /// 每个扫到的 Hub 会闭合为 <c>IKinnaIdentityResolver&lt;THub&gt;</c> 注册。
        /// 框架没有默认实现可回落：不配由端口守卫在启动期报错。
        /// </summary>
        public Type? IdentityResolver { get; set; }

        /// <summary>
        /// 准入端口的开放泛型实现（如 <c>typeof(HertaKinnaAdmission&lt;&gt;)</c>）。
        /// 每个扫到的 Hub 会闭合为 <c>IKinnaAdmission&lt;THub&gt;</c>，
        /// 替换核心默认的 <c>KinnaIdentityAdmission&lt;&gt;</c>（只校验身份完整性）。
        /// </summary>
        public Type? Admission { get; set; }

        /// <summary>
        /// 允许 Hub 继续用框架默认准入。默认 <c>false</c>：端口守卫在启动期发现仍是默认准入就拒绝启动，
        /// 防止新加 Hub 漏配业务准入却照样能连、能收消息。确实要用默认值时显式置 <c>true</c>。
        /// </summary>
        public bool AllowDefaultAdmission { get; set; }

        /// <summary>
        /// 除装配类型所在程序集之外，还要扫描 Hub（以及 Pusher）的程序集。
        /// </summary>
        public List<Assembly> ExtraAssemblies { get; } = [];

        /// <summary>
        /// 每个 Hub 的代码覆盖：在配置项（<c>VivOptions:KinnaOption:Hubs</c> 按 <c>HubName</c> 匹配）之上执行，
        /// 与 <c>AddKinna&lt;THub&gt;(configure)</c> 的回调等价。参数为（Hub 类型, 该 Hub 的配置副本）。
        /// </summary>
        public Action<Type, KinnaOptions>? ConfigureHub { get; set; }
    }
}
