namespace Viv.Kinna.Options
{
    /// <summary>
    /// 单个 Hub 的配置访问口（非泛型基口，供按运行时 Type 反射解析的启动校验使用）。
    /// </summary>
    public interface IKinnaHubOptions
    {
        KinnaOptions Options { get; }
    }

    /// <summary>
    /// 单个 Hub 的配置访问口。核心在注册期组装一次配置（配置项 + 代码回调），
    /// 会话、传输模块与启动校验都从这里取同一份实例，避免各自重新组装导致回调执行多次或结果不一致。
    /// </summary>
    public interface IKinnaHubOptions<THub> : IKinnaHubOptions where THub : class
    {
    }
}
