namespace Viv.Herta.Link;

/// <summary>
/// Kinna 装配类型：只用于圈定 Hub 所在程序集。
/// <c>AddKinnaFromAssembly&lt;HertaKinnaAssembly&gt;()</c> 会把本程序集里所有继承
/// <c>KinnaHubBase&lt;Self&gt;</c> 的 Hub（<c>ChatHub</c>、<c>LineHub</c>…）连同核心运行时、
/// 两个传输、推送器与端口一起装配；新增 Hub 只要写 Hub 类，这里不用改。
/// </summary>
public sealed class HertaKinnaAssembly;
