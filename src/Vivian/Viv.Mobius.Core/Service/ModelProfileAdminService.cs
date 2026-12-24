using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Viv.Delusion.Magic;
using Viv.Entity.Database.Mobius;
using Viv.Entity.Enums;
using Viv.Momo;
using Viv.Mobius.Core.Entity.Dto.Agent;
using Viv.Mobius.Core.Entity.Vo.Agent;
using Viv.Mobius.Core.IService;
using Viv.Engine.Abstractions;
using Viv.Contracts.Abstractions;

namespace Viv.Mobius.Core.Service
{
    /// <summary>
    /// 模型档位管理实现。密钥单向：入参收明文、加密后写 ApiKeyCipher，出参只有 HasKey ——
    /// 管理后台不需要、也不该拿到可用的密钥原文。
    /// </summary>
    public class ModelProfileAdminService : IModelProfileAdminService, IVivDependency
    {
        private readonly IMomoDbContext _db;
        private readonly IApiKeyProtector _protector;
        private readonly IConfigChangeNotifier _notifier;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="db">库访问</param>
        /// <param name="protector">密钥加解密</param>
        /// <param name="notifier">配置失效通知</param>
        public ModelProfileAdminService(IMomoDbContext db, IApiKeyProtector protector, IConfigChangeNotifier notifier)
        {
            _db = db;
            _protector = protector;
            _notifier = notifier;
        }

        /// <inheritdoc />
        public async Task<VivApiResult> ListAsync(string? profileKey, int pageIndex, int pageSize)
        {
            var rows = await _db.FindListAsync<OtModelProfile>(x => profileKey == null || x.ProfileKey == profileKey);
            var ordered = rows.OrderBy(x => x.ProfileKey).ThenBy(x => x.Priority).ThenBy(x => x.Id).Select(ToItem).ToList();
            return VivApiResult.Success(AdminPaging.Create(ordered, pageIndex, pageSize));
        }

        /// <inheritdoc />
        public async Task<VivApiResult> GetAsync(long id)
        {
            var row = await _db.FindAsync<OtModelProfile>(id);
            return row is null ? VivApiResult.Failed("模型档位不存在") : VivApiResult.Success(ToDetail(row));
        }

        /// <inheritdoc />
        public async Task<VivApiResult> CreateAsync(CreateModelProfileRequest request)
        {
            if (request is null) return VivApiResult.Failed("请求体不能为空");

            var invalid = Validate(request.ProfileKey, request.ProviderType, request.ApiUrl, request.Model);
            if (invalid is not null) return VivApiResult.Failed(invalid);

            var row = new OtModelProfile
            {
                Id = IdMagic.NextId(),
                ProfileKey = request.ProfileKey.Trim(),
                ProviderType = (EmProviderType)request.ProviderType,
                ApiUrl = request.ApiUrl.Trim(),
                ApiKeyCipher = EncryptKey(request.ApiKey),
                Model = request.Model.Trim(),
                Temperature = request.Temperature,
                MaxOutputTokens = request.MaxOutputTokens,
                TimeoutSeconds = request.TimeoutSeconds is > 0 ? request.TimeoutSeconds.Value : 60,
                Priority = request.Priority ?? 0,
                IsEnabled = request.IsEnabled ?? true,
                Remark = request.Remark,
                CreatedAt = DateTimeOffset.UtcNow
            };

            if (!await _db.InsertAsync(row)) return VivApiResult.Failed("写入模型档位失败");

            _notifier.Notify(profileKey: row.ProfileKey);
            return VivApiResult.Success(ToDetail(row));
        }

        /// <inheritdoc />
        public async Task<VivApiResult> UpdateAsync(UpdateModelProfileRequest request)
        {
            if (request is null) return VivApiResult.Failed("请求体不能为空");

            var row = await _db.FindAsync<OtModelProfile>(request.Id);
            if (row is null) return VivApiResult.Failed("模型档位不存在");

            var invalid = Validate(request.ProfileKey, request.ProviderType, request.ApiUrl, request.Model);
            if (invalid is not null) return VivApiResult.Failed(invalid);

            var oldKey = row.ProfileKey;
            row.ProfileKey = request.ProfileKey.Trim();
            row.ProviderType = (EmProviderType)request.ProviderType;
            row.ApiUrl = request.ApiUrl.Trim();
            row.Model = request.Model.Trim();
            row.Temperature = request.Temperature;
            row.MaxOutputTokens = request.MaxOutputTokens;
            row.TimeoutSeconds = request.TimeoutSeconds is > 0 ? request.TimeoutSeconds.Value : 60;
            row.Priority = request.Priority ?? 0;
            row.IsEnabled = request.IsEnabled ?? row.IsEnabled;
            row.Remark = request.Remark;
            row.UpdatedAt = DateTimeOffset.UtcNow;

            // null = 前端没带这一项（不动现有密钥）；空串 = 明确要清掉；非空 = 换新密钥
            if (request.ApiKey is not null) row.ApiKeyCipher = EncryptKey(request.ApiKey);

            if (!await _db.UpdateAsync(row)) return VivApiResult.Failed("修改模型档位失败");

            _notifier.Notify(profileKey: oldKey);
            if (!string.Equals(oldKey, row.ProfileKey, StringComparison.Ordinal)) _notifier.Notify(profileKey: row.ProfileKey);

            return VivApiResult.Success(ToDetail(row));
        }

        /// <inheritdoc />
        public async Task<VivApiResult> SetEnabledAsync(long id, bool isEnabled, bool force)
        {
            var row = await _db.FindAsync<OtModelProfile>(id);
            if (row is null) return VivApiResult.Failed("模型档位不存在");

            if (!isEnabled && !force)
            {
                // 停掉某档位唯一启用的一行 = 用这个档位的 Agent 当场装不出来，先算清有多少个再让人显式确认
                var selfId = row.Id;
                var profileKey = row.ProfileKey;
                var siblings = await _db.FindListAsync<OtModelProfile>(x => x.ProfileKey == profileKey && x.IsEnabled && x.Id != selfId);
                if (siblings.Count == 0)
                {
                    var users = await _db.FindListAsync<OtAgent>(x => x.ModelProfile == profileKey && !x.IsDeleted);
                    if (users.Count > 0)
                        return VivApiResult.Failed($"该行是档位 {profileKey} 唯一启用的一行，还有 {users.Count} 个 Agent 在用；确认要停用请加 force=true");
                }
            }

            row.IsEnabled = isEnabled;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            if (!await _db.UpdateAsync(row)) return VivApiResult.Failed("修改模型档位失败");

            _notifier.Notify(profileKey: row.ProfileKey);
            return VivApiResult.Success(ToDetail(row));
        }

        /// <inheritdoc />
        public async Task<VivApiResult> ReencryptAsync(bool force)
        {
            // 会改写每一行的密文，属不可逆动作：不确认就只回一句提示，别顺手跑
            if (!force)
                return VivApiResult.Failed("重加密会把库里所有档位密钥换成当前主钥匙加密，请确认后加 force=true 再调");

            var rows = await _db.FindListAsync<OtModelProfile>(x => x.ApiKeyCipher != null);
            var result = new ModelProfileReencryptOutput { DedicatedKeyConfigured = _protector.DedicatedKeyConfigured };

            foreach (var row in rows)
            {
                if (string.IsNullOrEmpty(row.ApiKeyCipher)) continue;
                result.Total++;

                // 迁移前统计"还有多少行是旧钥匙"：迁移完这个数该掉到 0（专用钥匙没配时恒为 0）
                if (_protector.IsLegacyCipher(row.ApiKeyCipher)) result.LegacyBefore++;

                var plain = _protector.Decrypt(row.ApiKeyCipher);
                if (string.IsNullOrEmpty(plain))
                {
                    // 解不开的行原样留在库里，点名报出来 —— 隐式跳过等于让人以为迁完了
                    result.FailedKeys.Add(row.ProfileKey);
                    continue;
                }

                row.ApiKeyCipher = _protector.Encrypt(plain);
                row.UpdatedAt = DateTimeOffset.UtcNow;

                if (await _db.UpdateAsync(row)) result.Reencrypted++;
                else result.FailedKeys.Add(row.ProfileKey);
            }

            // 明文没变，缓存里的客户端继续可用（重加密只换密文），所以不清档位缓存。
            // 走一次 Notify 是为了把版本推高一格：别的实例若正在重读库，让它们看到新的密文
            if (result.Reencrypted > 0) _notifier.Notify();

            return VivApiResult.Success(result);
        }

        /// <summary>
        /// 明文密钥转密文。空白一律落 NULL：存空串会让运行期走到"解密失败"那条 Error 上，
        /// 而 NULL 的语义是"这一行没配密钥"，两者不该混。
        /// </summary>
        private string? EncryptKey(string? plain) => string.IsNullOrEmpty(plain) ? null : _protector.Encrypt(plain);

        /// <summary>
        /// 共用校验：返回 null 表示通过，否则是给前端的失败原因
        /// </summary>
        private static string? Validate(string? profileKey, int providerType, string? apiUrl, string? model)
        {
            if (string.IsNullOrWhiteSpace(profileKey)) return "profileKey 不能为空";
            if (!Enum.IsDefined(typeof(EmProviderType), providerType)) return $"providerType 非法：{providerType}";
            if (string.IsNullOrWhiteSpace(apiUrl)) return "apiUrl 不能为空";
            if (string.IsNullOrWhiteSpace(model)) return "model 不能为空";
            return null;
        }

        /// <summary>
        /// 实体 → 列表项
        /// </summary>
        private static ModelProfileItemOutput ToItem(OtModelProfile x) => new()
        {
            Id = x.Id,
            ProfileKey = x.ProfileKey,
            ProviderType = (int)x.ProviderType,
            ApiUrl = x.ApiUrl,
            Model = x.Model,
            Priority = x.Priority,
            IsEnabled = x.IsEnabled,
            HasKey = !string.IsNullOrEmpty(x.ApiKeyCipher)
        };

        /// <summary>
        /// 实体 → 详情（绝不回 ApiKeyCipher）
        /// </summary>
        private static ModelProfileDetailOutput ToDetail(OtModelProfile x) => new()
        {
            Id = x.Id,
            ProfileKey = x.ProfileKey,
            ProviderType = (int)x.ProviderType,
            ApiUrl = x.ApiUrl,
            Model = x.Model,
            Temperature = x.Temperature,
            MaxOutputTokens = x.MaxOutputTokens,
            TimeoutSeconds = x.TimeoutSeconds,
            Priority = x.Priority,
            IsEnabled = x.IsEnabled,
            HasKey = !string.IsNullOrEmpty(x.ApiKeyCipher),
            Remark = x.Remark,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt
        };
    }
}
