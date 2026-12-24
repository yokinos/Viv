using Viv.Apex.Core.Entity.CacheBucket;
using Viv.Delusion.Generic;
using Viv.Elysia.Abstractions;
using Viv.Entity.Database.Apex;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.IRepository
{
    /// <summary>
    /// 用户仓储接口
    /// </summary>
    public interface IUserRepository
    {
        /// <summary>
        /// 新增用户
        /// </summary>
        Task<bool> AddUserAsync(AtUser user);

        /// <summary>
        /// 更新用户
        /// </summary>
        Task<bool> UpdateUserAsync(AtUser user);

        /// <summary>
        /// 物理删除用户
        /// </summary>
        Task<bool> DeleteUserAsync(long userId);

        /// <summary>
        /// 软删除用户
        /// </summary>
        Task<bool> SoftDeleteUserAsync(long userId);

        /// <summary>
        /// 根据Id获取用户
        /// </summary>
        Task<AtUser?> GetUserAsync(long userId);

        /// <summary>
        /// 根据手机号 + 用户类型 + 主体获取用户。
        /// 手机号只在主体内唯一（一个人可以在多家公司、多个机构任职，各一条账号），
        /// 所以必须带主体才能定位；平台账号不挂归属链，<paramref name="subjectId"/> 传 0。
        /// </summary>
        Task<AtUser?> GetUserByPhoneAsync(string phone, EmUserType userType, long subjectId);

        /// <summary>
        /// 分页查询用户
        /// </summary>
        Task<PagedList<AtUser>> GetUserPagedListAsync(IApiPagedRequest request);

        /// <summary>
        /// 取用户的缓存桶
        /// </summary>
        Task<UserBucket?> GetUserBucketAsync(long userId);

        /// <summary>
        /// 取用户绑定的角色列表
        /// </summary>
        Task<List<AtUserRole>> GetUserRolesAsync(long userId);

        /// <summary>
        /// 新增角色
        /// </summary>
        Task<bool> AddRoleAsync(AtUserRole role);

        /// <summary>
        /// 更新角色
        /// </summary>
        Task<bool> UpdateRoleAsync(AtUserRole role);

        /// <summary>
        /// 物理删除角色
        /// </summary>
        Task<bool> DeleteRoleAsync(long roleId);

        /// <summary>
        /// 软删除角色
        /// </summary>
        Task<bool> SoftDeleteRoleAsync(long roleId);

        /// <summary>
        /// 根据Id获取角色
        /// </summary>
        Task<AtUserRole?> GetRoleAsync(long roleId);

        /// <summary>
        /// 分页查询角色
        /// </summary>
        Task<PagedList<AtUserRole>> GetRolePagedListAsync(IApiPagedRequest request);

        /// <summary>按用户类型和登录名找未删除账号。没有返回 null。</summary>
        Task<AtUser?> FindByNameAsync(EmUserType userType, string name);

        /// <summary>按用户类型和角色编码找未删除角色。没有返回 null。</summary>
        Task<AtUserRole?> FindRoleByCodeAsync(EmUserType userType, string roleCode);

        /// <summary>这些用户当前的角色关联。</summary>
        Task<List<AtUserRoleRelation>> ListRelationsByUsersAsync(IReadOnlyList<long> userIds);

        /// <summary>用给定角色替换用户现有关联。空列表等于全部摘掉。</summary>
        Task ReplaceUserRolesAsync(long userId, IReadOnlyList<long> roleIds);

        /// <summary>是否还有用户挂着这个角色。</summary>
        Task<bool> RoleInUseAsync(long roleId);

        /// <summary>挂着这个角色的用户 Id。授权变更后用来清他们的权限缓存。</summary>
        Task<List<long>> ListUserIdsByRoleAsync(long roleId);

        /// <summary>这些角色当前的应用授权行。</summary>
        Task<List<AtUserRoleApp>> ListRoleAppsAsync(IReadOnlyList<long> roleIds);

        /// <summary>用给定应用授权替换角色现有授权。空列表等于全部拿掉。</summary>
        Task ReplaceRoleAppsAsync(long roleId, IReadOnlyList<AtUserRoleApp> relations);
    }
}
