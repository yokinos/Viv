using Autofac.Features.Indexed;
using System;
using System.Collections.Generic;
using System.Text;
using Viv.Apex.Core.Entity.Dto.Account;
using Viv.Apex.Core.Entity.Vo.Account;
using Viv.Apex.Core.IService;
using Viv.Apex.Core.Module.Login;
using Viv.Contracts.Interface;
using Viv.Elysia.Logging;
using Viv.Engine.Abstractions;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    public class AccountService : IAccountService
    {
        private readonly IIndex<EmUserType, ILoginContract> _loginImpls;
        private readonly IOperationLogScope? _operationLog;

        public AccountService(IIndex<EmUserType, ILoginContract> loginImpls, IOperationLogScope? operationLog = null)
        {
            _loginImpls = loginImpls;
            _operationLog = operationLog;
        }

        public async Task<VivApiResult<LoginOutput>> LoginAsync(LoginRequest request)
        {
            var isExist = _loginImpls.TryGetValue(request.UserType, out var loginImpl);
            if (!isExist || loginImpl == null)
            {
                return VivApiResult<LoginOutput>.Failed("未知的用户类型");
            }

            var result = await loginImpl.LoginAsync(request);
            if (!result.IsSuccess)
            {
                return VivApiResult<LoginOutput>.Failed(result.Message);
            }

            if (result.Data?.UserId is > 0)
            {
                _operationLog?.Target("User", result.Data.UserId);
            }

            return VivApiResult<LoginOutput>.Success("登录成功", result.Data);
        }

        public async Task<VivApiResult> LogoutAsync(LoginoutRequest request)
        {
            var isExist = _loginImpls.TryGetValue(request.UserType, out var loginImpl);
            if (!isExist || loginImpl == null)
            {
                return VivApiResult<LoginOutput>.Failed("未知的用户类型");
            }

            var flag = await loginImpl.LogoutAsync(request);
            if (!flag)
            {
                return VivApiResult<LoginOutput>.Failed("退出登录失败，请重试");
            }

            return VivApiResult<LoginOutput>.Success("退出登录成功");
        }

        public async Task<VivApiResult<LoginOutput>> RefreshTokenAsync(RefreshRequest request)
        {
            var isExist = _loginImpls.TryGetValue(request.UserType, out var loginImpl);
            if (!isExist || loginImpl == null)
            {
                return VivApiResult<LoginOutput>.Failed("未知的用户类型");
            }

            var result = await loginImpl.RefreshTokenAsync(request);
            if (!result.IsSuccess)
            {
                return VivApiResult<LoginOutput>.Failed(result.Message);
            }

            return VivApiResult<LoginOutput>.Success("刷新成功", result.Data);
        }
    }
}
