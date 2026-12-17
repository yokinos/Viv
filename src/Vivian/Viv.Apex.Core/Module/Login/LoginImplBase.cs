using Viv.Apex.Core.Entity.Dto.Account;
using Viv.Apex.Core.Entity.Vo.Account;
using Viv.Apex.Core.IRepository;
using Viv.Contracts.Interface;
using Viv.Contracts.Models;
using Viv.Delusion;
using Viv.Delusion.Extension;
using Viv.Delusion.Security;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;
using Viv.SignGate.Proxy.Clients;
using Viv.SignGate.Proxy.Contracts;

namespace Viv.Apex.Core.Module.Login
{
    public class LoginImplBase
    {
        /// <summary>写入 token <c>Provider</c> claim 的提供方标识，需与 SignGate 配置白名单一致。</summary>
        private const string Provider = "apex";

        protected readonly ISignGateClient _signGate;

        protected readonly IUserRepository _userRepository;

        protected readonly IClientAppRepository _clientAppRepository;

        public LoginImplBase(ISignGateClient signGate, IUserRepository userRepository, IClientAppRepository clientAppRepository)
        {
            _signGate = signGate;
            _userRepository = userRepository;
            _clientAppRepository = clientAppRepository;
        }

        /// <summary>
        /// 凭据校验通过后向登录中心换取统一令牌，并组装登录输出。
        /// </summary>
        /// <param name="clientAppId">客户端应用主键（<c>AtClientApp.Id</c>），token claim 里放的就是它</param>
        /// <param name="user">登录用户</param>
        public virtual async Task<FuncResult<LoginOutput>> BuildLoginOutputAsync(long clientAppId, AtUser user)
        {
            var roles = await _userRepository.GetUserRolesAsync(user.Id);
            var roleCodes = roles
                .Where(static role => role.Status == EmStatus.Enabled && !string.IsNullOrWhiteSpace(role.RoleCode))
                .Select(static role => role.RoleCode!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var minted = await _signGate.MintAsync(new MintTokenRequest
            {
                Provider = Provider,
                UserType = (int)user.UserType,
                UserId = user.Id,
                AppId = clientAppId,
                SubjectId = ResolveSubjectId(user),
                UserName = user.Name ?? string.Empty,
                Roles = roleCodes,
            });
            if (!minted.IsSuccess || minted.Data is null)
            {
                return FuncResult<LoginOutput>.Failed(minted.Error ?? "登录中心暂时不可用");
            }

            return FuncResult<LoginOutput>.Success("login success", BuildOutput(minted.Data, user));
        }

        /// <summary>
        /// token 里的数据域，也就是网关透传给下游的 <c>x-viv-subjectId</c>。
        ///
        /// 不能留 0：Kinna 准入要求 <c>SubjectId &gt; 0</c>（KinnaIdentityAdmission 会判「身份不完整」），
        /// TenantDataFilter 又会把 0 拼成 <c>TenantId == 0</c>，两条路都不是「平台」的语义。
        /// 平台账号统一取 <see cref="VivSubject.PlatformId"/>，其余按用户类型取对应的主体 Id。
        /// </summary>
        protected static long ResolveSubjectId(AtUser user)
        {
            // 平台账号：固定主体，不依赖任何归属链上的行
            if (user.UserType == EmUserType.Master)
            {
                return VivSubject.PlatformId;
            }

            // 其余按用户类型取归属链上的那一层（OrgId / CompanyId / TenantId）
            return AtUser.SubjectIdOf(user);
        }

        /// <summary>
        /// 校验客户端应用。入参是对外的 AppKey，返回的实体里带主键 ——
        /// 从这里往下（token claim、外键）一律用 <c>clientApp.Id</c>，不要再传字符串。
        /// </summary>
        public virtual async Task<FuncResult<AtClientApp>> ValidateAppAsync(string? appKey)
        {
            if (string.IsNullOrWhiteSpace(appKey))
            {
                return FuncResult<AtClientApp>.Failed("缺少客户端 AppKey");
            }

            var clientApp = await _clientAppRepository.GetAppByAppKeyAsync(appKey);
            if (clientApp == null)
            {
                return FuncResult<AtClientApp>.Failed("客户端不存在");
            }

            if (clientApp.Status != EmStatus.Enabled)
            {
                return FuncResult<AtClientApp>.Failed("客户端已禁用");
            }

            return FuncResult<AtClientApp>.Success(clientApp);
        }

        public virtual async Task<FuncResult<AtUser>> ValidateUserAsync(long userId)
        {
            var user = await _userRepository.GetUserAsync(userId);
            if (user == null || user.Status != EmStatus.Enabled)
            {
                return FuncResult<AtUser>.Failed("账号异常");
            }

            return await ValidateUserAsync(user);
        }

        /// <summary>
        /// 按「手机号 + 用户类型 + 主体」校验口令。
        /// 手机号只在<b>主体内</b>唯一：一个人可以在两家公司、多个机构任职，各有一条账号，
        /// 所以必须把本次登录选定的主体（由 <c>SubjectCode</c> 解析而来）一起传下去，
        /// 否则会捞到另一个主体的账号，或者因为同号多行直接抛异常。
        /// 平台账号不挂归属链，传 0。
        /// </summary>
        public virtual async Task<FuncResult<AtUser>> ValidateUserAsync(EmUserType userType, string userName, string password, long subjectId)
        {
            var user = await _userRepository.GetUserByPhoneAsync(userName, userType, subjectId);
            if (user is null)
            {
                return FuncResult<AtUser>.Failed("账号或者密码错误");
            }

            // 口令只认 PBKDF2 格式；needsRehash 表示口令正确但强度偏低（迭代次数落后于当前标准），登录后顺手升级
            if (!PasswordHash.Verify(user.Password, user.Salt, password, out var needsRehash))
            {
                return FuncResult<AtUser>.Failed("账号或者密码错误");
            }

            if (needsRehash)
            {
                await UpgradePasswordHashAsync(user, password);
            }

            return await ValidateUserAsync(user);
        }

        /// <summary>
        /// 迭代次数偏低的口令登录成功后按当前强度重写。升级失败不影响本次登录（密码已核对通过），下次登录再试。
        /// </summary>
        private async Task UpgradePasswordHashAsync(AtUser user, string password)
        {
            try
            {
                var (hash, salt) = PasswordHash.Hash(password);
                user.Password = hash;
                user.Salt = salt;
                await _userRepository.UpdateUserAsync(user);
            }
            catch (Exception)
            {
                // 写库失败就保持旧哈希；绝不能因为升级失败把已经通过校验的用户挡在门外
            }
        }

        public virtual async Task<FuncResult<AtUser>> ValidateUserAsync(AtUser user)
        {
            if (user.Status != EmStatus.Enabled)
            {
                return FuncResult<AtUser>.Failed("账号被禁用");
            }

            if (!user.IsSuperAdmin)
            {
                var roles = await _userRepository.GetUserRolesAsync(user.Id);
                if (roles.IsNullOrEmpty())
                {
                    return FuncResult<AtUser>.Failed("用户未绑定角色信息,无法登录");
                }

                if (!roles.Any(x => x.Status == EmStatus.Enabled))
                {
                    return FuncResult<AtUser>.Failed("用户绑定角色信息异常,无法登录");
                }
            }

            return FuncResult<AtUser>.Success(user);
        }

        /// <summary>
        /// 刷新令牌：向登录中心轮换刷新令牌，再按中心返回的身份复核账号状态。
        /// </summary>
        public virtual async Task<FuncResult<LoginOutput>> RefreshTokenAsync(RefreshRequest request)
        {
            var validateApp = await ValidateAppAsync(request.AppKey);
            if (!validateApp.IsSuccess)
            {
                return FuncResult<LoginOutput>.Failed(validateApp.Message);
            }

            var refreshed = await _signGate.RefreshAsync(request.RefreshToken);
            if (!refreshed.IsSuccess || refreshed.Data is null)
            {
                return FuncResult<LoginOutput>.Failed(refreshed.Error ?? "登录凭证已失效，请重新登录");
            }

            var tokens = refreshed.Data;
            if (tokens.AppId != validateApp.Data.Id
                || tokens.UserType != (int)request.UserType
                || (request.UserId > 0 && tokens.UserId != request.UserId))
            {
                return FuncResult<LoginOutput>.Failed("登录凭证已失效，请重新登录");
            }

            var user = await _userRepository.GetUserAsync(tokens.UserId);
            if (user is null || (int)user.UserType != tokens.UserType)
            {
                return FuncResult<LoginOutput>.Failed("登录凭证已失效，请重新登录");
            }

            var validateUser = await ValidateUserAsync(user);
            if (!validateUser.IsSuccess)
            {
                return FuncResult<LoginOutput>.Failed(validateUser.Message);
            }

            return FuncResult<LoginOutput>.Success("success", BuildOutput(tokens, validateUser.Data));
        }

        /// <summary>注销：吊销登录中心会话（按刷新令牌定位）。</summary>
        public virtual async Task<bool> LogoutAsync(LoginoutRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.RefreshToken))
            {
                return false;
            }

            return await _signGate.LogoutAsync(request.RefreshToken);
        }

        private static LoginOutput BuildOutput(SignGateTokenOutput tokens, AtUser user) => new()
        {
            AccessToken = tokens.AccessToken,
            AccessTokenExpires = tokens.AccessTokenExpiresAt.UtcDateTime,
            RefreshToken = tokens.RefreshToken,
            RefreshTokenExpires = tokens.RefreshTokenExpiresAt.UtcDateTime,
            AvatarUrl = user.AvatarUrl,
            Name = user.Name,
            NickName = user.NickName,
            Phone = user.Phone,
            UserId = user.Id,
        };
    }
}
