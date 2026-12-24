using Viv.Apex.Core.Entity.CacheBucket;
using Viv.Apex.Core.IRepository;
using Viv.Delusion.Extension;
using Viv.Delusion.Magic;
using Viv.Delusion.Generic;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;
using Viv.Redis;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Models;
using Viv.Elysia.Abstractions;

namespace Viv.Apex.Core.Repository
{
    /// <summary>
    /// 用户仓储
    /// </summary>
    public class UserRepository : DataAccessCacheBase<UserBucket>, IUserRepository
    {
        public UserRepository(IVivContext context, IMomoDbContext dbContext, IRedisService redisService, IDistributedLock distributedLock, ILoggerContract logger)
            : base(context, dbContext, redisService, distributedLock, logger)
        {
        }

        public async Task<bool> AddUserAsync(AtUser user)
        {
            var flag = await _dbContext.InsertAsync(user);
            if (flag)
            {
                await RefreshAsync(user.Id);
            }
            return flag;
        }

        public async Task<bool> UpdateUserAsync(AtUser user)
        {
            var flag = await _dbContext.UpdateAsync(user);
            if (flag)
            {
                await RefreshAsync(user.Id);
            }
            return flag;
        }

        public async Task<bool> DeleteUserAsync(long userId)
        {
            var flag = await _dbContext.DeleteAsync<AtUser>(x => x.Id == userId);
            if (flag)
            {
                await RefreshAsync(userId);
            }
            return flag;
        }

        public async Task<bool> SoftDeleteUserAsync(long userId)
        {
            var flag = await _dbContext.SoftDeleteAsync<AtUser>(x => x.Id == userId);
            if (flag)
            {
                await RefreshAsync(userId);
            }
            return flag;
        }

        public async Task<AtUser?> GetUserAsync(long userId)
        {
            var bucket = await GetCacheAsync(userId);
            return bucket?.User;
        }

        public async Task<AtUser?> GetUserByPhoneAsync(string phone, EmUserType userType, long subjectId)
        {
            var candidates = await _dbContext.FindListAsync<AtUser>(x => x.Phone == phone && x.UserType == userType && !x.IsDeleted);
            if (subjectId == VivSubject.PlatformId)
            {
                return candidates.Count == 1 ? candidates[0] : null;
            }

            var matches = candidates.Where(x => AtUser.SubjectIdOf(x) == subjectId).ToList();

            // 同一主体下同手机号命中多条，是数据本身串了；同样不做兜底选择
            return matches.Count == 1 ? matches[0] : null;
        }

        public async Task<PagedList<AtUser>> GetUserPagedListAsync(IApiPagedRequest request)
        {
            var (sql, parameter) = request.GetSqlQuery();
            return await _dbContext.PageAsync<AtUser>(sql, request.PageIndex, request.PageSize, parameter);
        }

        public async Task<UserBucket?> GetUserBucketAsync(long userId)
        {
            return await GetCacheAsync(userId);
        }

        public async Task<List<AtUserRole>> GetUserRolesAsync(long userId)
        {
            var relations = await _dbContext.FindListAsync<AtUserRoleRelation>(x => x.UserId == userId);
            var roleIds = relations.Select(x => x.RoleId).Distinct().ToList();
            if (roleIds.Count == 0)
            {
                return [];
            }

            return await _dbContext.FindListAsync<AtUserRole>(x => roleIds.Contains(x.Id));
        }

        public async Task<bool> AddRoleAsync(AtUserRole role)
        {
            return await _dbContext.InsertAsync(role);
        }

        public async Task<bool> UpdateRoleAsync(AtUserRole role)
        {
            return await _dbContext.UpdateAsync(role);
        }

        public async Task<bool> DeleteRoleAsync(long roleId)
        {
            return await _dbContext.DeleteAsync<AtUserRole>(roleId);
        }

        public async Task<bool> SoftDeleteRoleAsync(long roleId)
        {
            return await _dbContext.SoftDeleteAsync<AtUserRole>(roleId);
        }

        /// <summary>
        /// 根据Id获取角色
        /// </summary>
        public async Task<AtUserRole?> GetRoleAsync(long roleId)
        {
            return await _dbContext.SingleOrDefaultAsync<AtUserRole>(x => x.Id == roleId && !x.IsDeleted);
        }

        public async Task<PagedList<AtUserRole>> GetRolePagedListAsync(IApiPagedRequest request)
        {
            var (sql, parameter) = request.GetSqlQuery();
            return await _dbContext.PageAsync<AtUserRole>(sql, request.PageIndex, request.PageSize, parameter);
        }

        public async Task<AtUser?> FindByNameAsync(EmUserType userType, string name)
        {
            var rows = await _dbContext.FindListAsync<AtUser>(x => x.UserType == userType && x.Name == name && !x.IsDeleted);
            return rows.FirstOrDefault();
        }

        public async Task<AtUserRole?> FindRoleByCodeAsync(EmUserType userType, string roleCode)
        {
            var rows = await _dbContext.FindListAsync<AtUserRole>(x => x.UserType == userType && x.RoleCode == roleCode && !x.IsDeleted);
            return rows.FirstOrDefault();
        }

        public Task<List<AtUserRoleRelation>> ListRelationsByUsersAsync(IReadOnlyList<long> userIds)
        {
            if (userIds.Count == 0) return Task.FromResult(new List<AtUserRoleRelation>());
            return _dbContext.FindListAsync<AtUserRoleRelation>(x => userIds.Contains(x.UserId) && !x.IsDeleted);
        }

        public async Task ReplaceUserRolesAsync(long userId, IReadOnlyList<long> roleIds)
        {
            var wanted = roleIds.Distinct().ToHashSet();
            var existing = await _dbContext.FindListAsync<AtUserRoleRelation>(x => x.UserId == userId && !x.IsDeleted);
            foreach (var row in existing)
            {
                if (!wanted.Contains(row.RoleId))
                    await _dbContext.SoftDeleteAsync<AtUserRoleRelation>(row.Id);
            }

            var have = existing.Select(x => x.RoleId).ToHashSet();
            foreach (var roleId in wanted)
            {
                if (have.Contains(roleId)) continue;
                await _dbContext.InsertAsync(new AtUserRoleRelation
                {
                    Id = IdMagic.NextId(),
                    UserId = userId,
                    RoleId = roleId
                });
            }
        }

        public async Task<bool> RoleInUseAsync(long roleId)
        {
            var rows = await _dbContext.FindListAsync<AtUserRoleRelation>(x => x.RoleId == roleId && !x.IsDeleted);
            return rows.Count > 0;
        }

        public async Task<List<long>> ListUserIdsByRoleAsync(long roleId)
        {
            var rows = await _dbContext.FindListAsync<AtUserRoleRelation>(x => x.RoleId == roleId && !x.IsDeleted);
            return rows.Select(x => x.UserId).Distinct().ToList();
        }

        public Task<List<AtUserRoleApp>> ListRoleAppsAsync(IReadOnlyList<long> roleIds)
        {
            if (roleIds.Count == 0) return Task.FromResult(new List<AtUserRoleApp>());
            var ids = roleIds.ToList();
            return _dbContext.FindListAsync<AtUserRoleApp>(x => ids.Contains(x.RoleId) && !x.IsDeleted);
        }

        public async Task ReplaceRoleAppsAsync(long roleId, IReadOnlyList<AtUserRoleApp> relations)
        {
            var wanted = relations.ToDictionary(x => x.ClientAppId);
            var existing = await _dbContext.FindListAsync<AtUserRoleApp>(x => x.RoleId == roleId && !x.IsDeleted);

            foreach (var row in existing)
            {
                if (!wanted.TryGetValue(row.ClientAppId, out var next))
                {
                    await _dbContext.SoftDeleteAsync<AtUserRoleApp>(row.Id);
                    continue;
                }

                row.MenuMask = next.MenuMask;
                row.ButtonMask = next.ButtonMask;
                row.Status = next.Status;
                await _dbContext.UpdateAsync(row);
                wanted.Remove(row.ClientAppId);
            }

            foreach (var created in wanted.Values)
            {
                created.Id = IdMagic.NextId();
                created.RoleId = roleId;
                await _dbContext.InsertAsync(created);
            }
        }

        public override async Task<UserBucket?> GetDbAsync(params object[] keys)
        {
            var userId = keys[0].As<long>();
            var user = await _dbContext.SingleOrDefaultAsync<AtUser>(x => x.Id == userId && !x.IsDeleted);
            if (user == null) return null;

            return new UserBucket
            {
                User = user,
                UserBind = await _dbContext.SingleOrDefaultAsync<AtUserBind>(x => x.UserId == user.Id)
            };
        }
    }
}
