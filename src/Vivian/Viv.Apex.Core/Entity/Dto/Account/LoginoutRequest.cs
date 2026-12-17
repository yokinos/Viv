using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.Account
{
    public class LoginoutRequest : VivApiRequest
    {
        /// <summary>用户类型</summary>
        [Required]
        [DisplayName("用户类型")]
        public EmUserType UserType { get; set; }

        /// <summary>刷新令牌，用于定位并吊销登录中心会话</summary>
        [Required]
        [DisplayName("刷新令牌")]
        public string? RefreshToken { get; set; }
    }
}
