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
using Viv.Engine;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Service
{
    public class AccountService : IAccountService
    {
        private readonly IIndex<EmUserType, ILoginContract> _loginImpls;
        private readonly IDistributedLock _distributedLock;

        /// <summary>
        /// 操作日志的业务补充入口。<b>可选</b>：宿主没调 <c>AddVivOperationLog</c>（如 Worker）时为 null，
        /// 审计少一个对象标识，但不该让登录跟着解析失败。
        /// </summary>
        private readonly IOperationLogScope? _operationLog;

        public AccountService(IIndex<EmUserType, ILoginContract> loginImpls, IDistributedLock distributedLock,
            IOperationLogScope? operationLog = null)
        {
            _loginImpls = loginImpls;
            _distributedLock = distributedLock;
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

            // 登录请求本身没有登录态、UserId 取不到，但审计要记的对象正是这个账号 —— 只能从结果里补。
            // 标在成功分支不影响失败留痕：特性本身就会记失败，只是那种情况下不知道是谁。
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
