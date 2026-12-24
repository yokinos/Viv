using Viv.Contracts.Abstractions;
using Viv.Engine.Abstractions;
using Viv.Herta.Core.Entity.Dto.User;
using Viv.Herta.Core.Entity.Vo.User;
using Viv.Herta.Core.IRepository;
using Viv.Herta.Core.IService;

namespace Viv.Herta.Core.Service
{
    public class UserService : IUserService
    {
        /// <summary>一次批量查询的上限。会话列表一页就二十条，再大就是在扫库。</summary>
        private const int MaxProfileBatch = 100;

        private readonly IVivContext _context;
        private readonly IChatUserRepository _users;

        public UserService(IVivContext context, IChatUserRepository users)
        {
            _context = context;
            _users = users;
        }

        public async Task<VivApiResult> GetMeAsync()
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            var user = await _users.GetAsync(realmId, userId).ConfigureAwait(false);
            if (user == null)
                return VivApiResult.Failed("用户不存在");

            return VivApiResult<ChatUserMeOutput>.Success(new ChatUserMeOutput
            {
                UserId = user.Id,
                LoginCode = user.LoginCode,
                NickName = user.NickName,
                Avatar = user.Avatar,
                Signature = user.Signature
            });
        }

        public async Task<VivApiResult> GetProfilesAsync(GetProfilesRequest request)
        {
            if (!TryGetIdentity(out var realmId, out _))
                return VivApiResult.Failed("缺少登录身份");

            var ids = (request.UserIds ?? []).Where(x => x > 0).Distinct().ToList();
            if (ids.Count == 0)
                return VivApiResult<List<ChatUserProfileOutput>>.Success([]);

            if (ids.Count > MaxProfileBatch)
                return VivApiResult.Failed($"一次最多查询 {MaxProfileBatch} 个用户");

            // 查询条件带域：别的域里碰巧相同的 Id 不会出现在结果里，调用方也看不出它存不存在
            var users = await _users.GetManyAsync(realmId, ids).ConfigureAwait(false);

            var items = users.Select(x => new ChatUserProfileOutput
            {
                UserId = x.Id,
                NickName = x.NickName,
                Avatar = x.Avatar,
                Signature = x.Signature
            }).ToList();

            return VivApiResult<List<ChatUserProfileOutput>>.Success(items);
        }

        public async Task<VivApiResult> UpdateProfileAsync(UpdateProfileRequest request)
        {
            if (!TryGetIdentity(out var realmId, out var userId))
                return VivApiResult.Failed("缺少登录身份");

            if (request.NickName == null && request.Signature == null && request.Avatar == null)
                return VivApiResult.Success();

            var user = await _users.GetAsync(realmId, userId).ConfigureAwait(false);
            if (user == null)
                return VivApiResult.Failed("用户不存在");

            if (request.NickName != null)
            {
                var nickName = request.NickName.Trim();
                if (nickName.Length == 0)
                    return VivApiResult.Failed("昵称不能为空");

                user.NickName = nickName;
            }

            if (request.Signature != null)
                user.Signature = request.Signature.Trim();

            if (request.Avatar != null)
                user.Avatar = request.Avatar.Trim();

            if (!await _users.UpdateAsync(user).ConfigureAwait(false))
                return VivApiResult.Failed("资料保存失败");

            return VivApiResult.Success();
        }

        private bool TryGetIdentity(out long realmId, out long userId)
        {
            realmId = _context.SubjectId;
            userId = _context.UserId;
            return realmId > 0 && userId > 0;
        }
    }
}
