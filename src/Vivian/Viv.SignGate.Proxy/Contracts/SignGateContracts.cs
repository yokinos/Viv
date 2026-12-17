namespace Viv.SignGate.Proxy.Contracts
{
    /// <summary>
    /// 内部签发令牌请求。由已完成凭据校验的 provider 服务构造，经内部签名通道发给登录中心；
    /// 登录中心只校验调用方是否被允许代该 provider 签发，不接触账号库。
    /// </summary>
    public sealed class MintTokenRequest
    {
        /// <summary>身份提供方（如 <c>apex</c> / <c>herta</c>）</summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>用户类型（<c>EmUserType</c> 的数值），写入 token 的 <c>UserType</c> claim</summary>
        public int UserType { get; set; }

        /// <summary>账号在该 provider 内的用户 Id，写入 token 的 <c>sub</c> 与 <c>userId</c></summary>
        public long UserId { get; set; }

        /// <summary>客户端应用 Id</summary>
        public long AppId { get; set; }

        /// <summary>目标应用的数据隔离主体 Id（必须 &gt; 0，0 留给匿名/后台任务）</summary>
        public long SubjectId { get; set; }

        /// <summary>用户名/展示名</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>角色编码列表，写入标准角色 claim</summary>
        public List<string> Roles { get; set; } = [];
    }

    /// <summary>刷新令牌请求。</summary>
    public sealed class RefreshTokenRequest
    {
        /// <summary>刷新令牌（<c>{sessionId}.{secret}</c>）</summary>
        public string RefreshToken { get; set; } = string.Empty;
    }

    /// <summary>注销请求。</summary>
    public sealed class LogoutRequest
    {
        /// <summary>刷新令牌；命中会话后吊销该会话</summary>
        public string RefreshToken { get; set; } = string.Empty;
    }

    /// <summary>登录中心签发结果。</summary>
    public sealed class SignGateTokenOutput
    {
        /// <summary>访问令牌（JWT）</summary>
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>访问令牌过期时刻（UTC）</summary>
        public DateTimeOffset AccessTokenExpiresAt { get; set; }

        /// <summary>刷新令牌（<c>{sessionId}.{secret}</c>，服务端只存哈希）</summary>
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>刷新令牌过期时刻（UTC）</summary>
        public DateTimeOffset RefreshTokenExpiresAt { get; set; }

        /// <summary>会话 Id，与访问令牌的 <c>SessionId</c> claim 一致</summary>
        public string SessionId { get; set; } = string.Empty;

        /// <summary>身份提供方（会话归属，刷新时回传给调用方定位账号）</summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>用户类型（<c>EmUserType</c> 数值）</summary>
        public int UserType { get; set; }

        /// <summary>账号在 provider 内的用户 Id</summary>
        public long UserId { get; set; }

        /// <summary>客户端应用 Id</summary>
        public long AppId { get; set; }

        /// <summary>目标应用的数据隔离主体 Id</summary>
        public long SubjectId { get; set; }

        /// <summary>用户名/展示名</summary>
        public string UserName { get; set; } = string.Empty;
    }

    /// <summary>登录中心业务结果：失败只带可展示原因，不抛异常。</summary>
    public sealed class SignGateResult<T>
    {
        public bool IsSuccess { get; private init; }

        public string? Error { get; private init; }

        public T? Data { get; private init; }

        public static SignGateResult<T> Success(T data) => new() { IsSuccess = true, Data = data };

        public static SignGateResult<T> Failed(string error) => new() { IsSuccess = false, Error = error };
    }
}
