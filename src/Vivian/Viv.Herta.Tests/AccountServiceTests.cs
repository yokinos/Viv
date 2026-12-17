using System.Security.Cryptography;
using Viv.Delusion.Security;
using Viv.Entity.Database.Herta;
using Viv.Entity.Enums;
using Viv.Fakes;
using Viv.Herta.Core.Entity.Dto.Account;
using Viv.Herta.Core.Service;
using Viv.SignGate.Proxy.Contracts;

namespace Viv.Herta.Tests
{
    /// <summary>登录前的客户端校验：AppId 会写进 token，不能等连接准入再查。</summary>
    public class AccountServiceTests
    {
        private const long SubjectId = 1;
        private const long AppId = 7;

        /// <summary>刻意与 SubjectId 不同：「签名用的是主体还是域」必须能被断言看出来。</summary>
        private const long RealmId = 500;

        private static (AccountService Service, StubApexAppService ClientApps, StubChatUserRepository Users, StubSignGateClient Tokens) Create()
        {
            var users = new StubChatUserRepository();

            // 用框架的同一份实现生成口令：测试数据必须和生产写入的格式一致，
            // 否则「口令验证通过」这条路径永远测不到真实的哈希串格式。
            var (hash, salt) = PasswordHash.Hash("secret123");

            users.Users.Add(new EtChatUser
            {
                Id = 100,
                RealmId = RealmId,
                OwnerSubjectId = SubjectId,
                UserType = EmUserType.EndUser,
                LoginCode = "alice",
                Password = hash,
                Salt = salt,
                NickName = "Alice"
            });

            var clientApps = new StubApexAppService();
            var signGate = new StubSignGateClient();
            var service = new AccountService(users, signGate, clientApps);
            return (service, clientApps, users, signGate);
        }

        private static HertaLoginRequest LoginRequest() => new()
        {
            SubjectId = SubjectId,
            AppId = AppId,
            LoginCode = "alice",
            Password = "secret123"
        };

        [Fact]
        public async Task HertaLogin_Apex不认识这个AppId_拒绝且不签发token()
        {
            var (service, _, _, _) = Create();

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.False(result.Code >= 200);
            Assert.Contains("客户端不存在", result.Message);
        }

        [Fact]
        public async Task HertaLogin_AppId有效_正常签发()
        {
            var (service, clientApps, _, _) = Create();
            clientApps.Allowed.Add(AppId);

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.True(result.Code >= 200);
            Assert.Equal(AppId, clientApps.LastAppId);
            Assert.NotNull(result.Data);
            Assert.StartsWith("token-", result.Data!.Token);
        }

        [Fact]
        public async Task HertaLogin_低强度旧口令_登录后自动升级()
        {
            var (service, clientApps, users, _) = Create();
            clientApps.AllowAll = true;

            // 造一条「算法正确但迭代次数偏低」的口令串：将来把默认迭代调高后，存量口令就是这个形态
            var saltBytes = RandomNumberGenerator.GetBytes(16);
            var weakKey = Rfc2898DeriveBytes.Pbkdf2(
                "secret123", saltBytes, 1_000, HashAlgorithmName.SHA256, 32);
            users.Users[0].Password = $"pbkdf2-sha256$1000${Convert.ToBase64String(weakKey)}";
            users.Users[0].Salt = Convert.ToBase64String(saltBytes);

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.True(result.Code >= 200);
            Assert.Equal(1, users.UpdateCalls);
            Assert.StartsWith("pbkdf2-sha256$100000$", users.Users[0].Password);
        }

        [Fact]
        public async Task HertaLogin_归属与类型取自库里那一行()
        {
            var (service, clientApps, users, _) = Create();
            clientApps.AllowAll = true;
            users.Users[0].UserType = EmUserType.CompanyUser;

            await service.HertaLoginAsync(LoginRequest());

            // 请求里没有 UserType 字段，能拿到 CompanyUser 只可能来自库
            Assert.Equal((int)EmUserType.CompanyUser, clientApps.LastUserType);
            Assert.Equal(SubjectId, clientApps.LastSubjectId);
        }

        [Fact]
        public async Task HertaLogin_token里的SubjectId装的是域不是主体()
        {
            var (service, clientApps, _, signGate) = Create();
            clientApps.AllowAll = true;

            await service.HertaLoginAsync(LoginRequest());

            // 下游（ChatService / Kinna 准入）把 token 的 SubjectId 当隔离键用。
            // 这里装了主体 Id 的话，聊天就退回「按主体隔离」，跨主体对话无从谈起。
            Assert.Equal(RealmId, signGate.LastMintRequest!.SubjectId);
            Assert.NotEqual(SubjectId, signGate.LastMintRequest.SubjectId);
            Assert.Equal("herta", signGate.LastMintRequest.Provider);
            Assert.Equal((int)EmUserType.EndUser, signGate.LastMintRequest.UserType);

            // 授权校验必须反过来用主体 Id —— 它问的是「这个主体买了这个 App 没」
            Assert.Equal(SubjectId, clientApps.LastSubjectId);
        }

        [Fact]
        public async Task HertaLogin_主体未开通该应用_拒绝且不签发token()
        {
            var (service, clientApps, _, _) = Create();
            clientApps.Allowed.Add(AppId);
            clientApps.AllowedSubjectId = SubjectId + 1;

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.False(result.Code >= 200);
            Assert.Contains("未开通", result.Message);
        }

        [Fact]
        public async Task 注册_一律落C端用户()
        {
            var (service, clientApps, users, _) = Create();
            clientApps.AllowAll = true;

            var result = await service.RegisterAsync(new HertaRegisterRequest
            {
                SubjectId = SubjectId,
                AppId = AppId,
                LoginCode = "bob",
                Password = "secret123"
            });

            Assert.True(result.Code >= 200);
            Assert.Equal(EmUserType.EndUser, users.Users.Single(x => x.LoginCode == "bob").UserType);
        }

        [Fact]
        public async Task 注册_主体未开通该应用_拒绝且不落库()
        {
            var (service, clientApps, users, _) = Create();
            clientApps.Allowed.Add(AppId);
            clientApps.AllowedSubjectId = SubjectId + 1;

            var result = await service.RegisterAsync(new HertaRegisterRequest
            {
                SubjectId = SubjectId,
                AppId = AppId,
                LoginCode = "bob",
                Password = "secret123"
            });

            Assert.False(result.Code >= 200);
            Assert.Contains("未开通", result.Message);
            Assert.DoesNotContain(users.Users, x => x.LoginCode == "bob");
        }

        [Fact]
        public async Task 注册_按C端用户查租户授权表()
        {
            var (service, clientApps, _, _) = Create();
            clientApps.AllowAll = true;

            await service.RegisterAsync(new HertaRegisterRequest
            {
                SubjectId = SubjectId,
                AppId = AppId,
                LoginCode = "bob",
                Password = "secret123"
            });

            Assert.Equal((int)EmUserType.EndUser, clientApps.LastUserType);
            Assert.Equal(SubjectId, clientApps.LastSubjectId);
        }

        /// <summary>
        /// 必填项必须在基类校验这一层就被挡住：值类型 long 上标 [Required] 是无效的，
        /// 只有换成 long? 才会真正因为「没传」而失败。这条测试就是防止以后又改回 long。
        /// </summary>
        [Fact]
        public void 注册请求_缺必填项由基类校验拦截()
        {
            var missingSubject = new HertaRegisterRequest
            {
                AppId = AppId, LoginCode = "bob", Password = "secret123"
            };
            Assert.Contains("租户", missingSubject.Validate());

            var missingApp = new HertaRegisterRequest
            {
                SubjectId = SubjectId, LoginCode = "bob", Password = "secret123"
            };
            Assert.Contains("AppId", missingApp.Validate());

            // 传 0 与没传是两回事：[Required] 放行、[Range] 拦住
            var zeroApp = new HertaRegisterRequest
            {
                SubjectId = SubjectId, AppId = 0, LoginCode = "bob", Password = "secret123"
            };
            Assert.Contains("AppId", zeroApp.Validate());

            var valid = new HertaRegisterRequest
            {
                SubjectId = SubjectId, AppId = AppId, LoginCode = "bob", Password = "secret123"
            };
            Assert.Equal(string.Empty, valid.Validate());
        }

        [Fact]
        public void 登录请求_缺必填项由基类校验拦截()
        {
            var missingSubject = new HertaLoginRequest
            {
                AppId = AppId, LoginCode = "alice", Password = "secret123"
            };
            Assert.Contains("租户", missingSubject.Validate());

            var missingApp = new HertaLoginRequest
            {
                SubjectId = SubjectId, LoginCode = "alice", Password = "secret123"
            };
            Assert.Contains("AppId", missingApp.Validate());

            var valid = new HertaLoginRequest
            {
                SubjectId = SubjectId, AppId = AppId, LoginCode = "alice", Password = "secret123"
            };
            Assert.Equal(string.Empty, valid.Validate());
        }

        [Fact]
        public async Task HertaLogin_登录中心拒绝时不签发token()
        {
            var (service, clientApps, _, signGate) = Create();
            clientApps.AllowAll = true;
            signGate.MintResult = SignGateResult<SignGateTokenOutput>.Failed("登录中心暂时不可用");

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.False(result.Code >= 200);
            Assert.Contains("登录中心", result.Message);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task HertaLogin_返回中心签发的刷新令牌与会话()
        {
            var (service, clientApps, _, _) = Create();
            clientApps.AllowAll = true;

            var result = await service.HertaLoginAsync(LoginRequest());

            Assert.True(result.Code >= 200);
            Assert.Equal("sid-1.refresh", result.Data!.RefreshToken);
            Assert.Equal("sid-1", result.Data.SessionId);
            Assert.True(result.Data.RefreshTokenExpiresAt > DateTimeOffset.UtcNow);
        }

        [Fact]
        public async Task 刷新_转发刷新令牌并按域与用户组装输出()
        {
            var (service, _, _, signGate) = Create();
            signGate.RefreshResult = SignGateResult<SignGateTokenOutput>.Success(new SignGateTokenOutput
            {
                AccessToken = "new-token",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30),
                RefreshToken = "sid-2.refresh",
                RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
                SessionId = "sid-2",
                Provider = "herta",
                UserType = (int)EmUserType.EndUser,
                UserId = 100,
                AppId = AppId,
                SubjectId = RealmId,
                UserName = "Alice",
            });

            var result = await service.RefreshAsync(new HertaRefreshRequest { RefreshToken = "sid-1.refresh" });

            Assert.True(result.Code >= 200);
            Assert.Equal("sid-1.refresh", signGate.LastRefreshToken);
            Assert.Equal("new-token", result.Data!.Token);
            Assert.Equal("sid-2.refresh", result.Data.RefreshToken);
            Assert.Equal("sid-2", result.Data.SessionId);
            Assert.Equal(100, result.Data.ChatUserId);
            Assert.Equal("Alice", result.Data.NickName);
        }

        [Fact]
        public async Task 刷新_非herta会话被拒绝()
        {
            var (service, _, _, signGate) = Create();
            signGate.RefreshResult = SignGateResult<SignGateTokenOutput>.Success(new SignGateTokenOutput
            {
                Provider = "apex",
                UserId = 100,
                SubjectId = RealmId,
            });

            var result = await service.RefreshAsync(new HertaRefreshRequest { RefreshToken = "sid-1.refresh" });

            Assert.False(result.Code >= 200);
        }

        [Fact]
        public async Task 注销_透传刷新令牌并返回吊销结果()
        {
            var (service, _, _, signGate) = Create();
            signGate.LogoutResult = true;

            var ok = await service.LogoutAsync(new HertaLogoutRequest { RefreshToken = "sid-1.refresh" });
            Assert.True(ok.Code >= 200);
            Assert.Equal("sid-1.refresh", signGate.LastLogoutToken);

            signGate.LogoutResult = false;
            var failed = await service.LogoutAsync(new HertaLogoutRequest { RefreshToken = "sid-1.refresh" });
            Assert.False(failed.Code >= 200);
        }
    }
}
