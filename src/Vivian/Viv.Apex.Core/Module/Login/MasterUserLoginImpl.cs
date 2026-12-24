using System;
using System.Threading.Tasks;
using Viv.Apex.Core.Entity.Dto.Account;
using Viv.Apex.Core.Entity.Vo.Account;
using Viv.Apex.Core.IRepository;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Attributes;
using Viv.Contracts.Abstractions.Models;
using Viv.Delusion;
using Viv.Entity.Enums;
using Viv.SignGate.Proxy.Clients;

namespace Viv.Apex.Core.Module.Login
{
    [VivDependency(EmUserType.Master)]
    public class MasterUserLoginImpl : LoginImplBase, ILoginContract, IVivDependency
    {
        public MasterUserLoginImpl(ISignGateClient signGate, IUserRepository userRepository, IClientAppRepository clientAppRepository)
            : base(signGate, userRepository, clientAppRepository)
        {

        }

        public async Task<FuncResult<LoginOutput>> LoginAsync(LoginRequest request)
        {
            if (request.UserType != EmUserType.Master)
            {
                return FuncResult<LoginOutput>.Failed("登录类型非法");
            }

            var validateApp = await ValidateAppAsync(request.AppKey);
            if (!validateApp.IsSuccess)
            {
                return FuncResult<LoginOutput>.Failed(validateApp.Message);
            }

            var clientAppId = validateApp.Data.Id;
            var validateUser = await ValidateUserAsync(request.UserType, request.UserName, request.Password, VivSubject.PlatformId);
            if (!validateUser.IsSuccess)
            {
                return FuncResult<LoginOutput>.Failed(validateUser.Message);
            }

            return await BuildLoginOutputAsync(clientAppId, validateUser.Data);
        }
    }
}