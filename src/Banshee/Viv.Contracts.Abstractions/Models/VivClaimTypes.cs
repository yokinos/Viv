using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Abstractions.Models
{
    /// <summary>
    /// Viv 自定义 JWT Claim 类型。签发（JwtTokenService）、网关透传、下游解析共用，
    /// 避免魔法字符串漂移。与 RequestTokenResolver 的 x-viv-* Header 契约一一对应。
    /// </summary>
    public static class VivClaimTypes
    {
        /// <summary>
        /// 客户端 AppId —— 网关透传给下游的 x-viv-appid 头
        /// </summary>
        public const string AppId = "AppId";

        /// <summary>
        /// 数据隔离标识[SubjectId] —— 下游的 SubjectId 即此值（x-viv-subjectid 头）
        /// </summary>
        public const string SubjectId = "SubjectId";

        /// <summary>
        /// 身份提供方标识（如 <c>apex</c> / <c>herta</c>）。由登录中心写入，下游按它区分
        /// <see cref="UserId"/> 属于哪套账号体系。
        /// </summary>
        public const string Provider = "Provider";

        /// <summary>
        /// 登录中心会话 Id。刷新/注销按它定位会话；访问令牌过期前仍以无状态验签为准。
        /// </summary>
        public const string SessionId = "SessionId";
    }
}
