using System;
using Viv.Entity.Enums;
using Viv.Momo.Base;
using Viv.Momo.Interface;

namespace Viv.Entity.Database.Apex
{
    /// <summary>
    /// 套餐与客户端应用的当前关联。一套版本可绑定多个 App。
    /// 保存版本时把勾选的菜单、动作按位折进掩码列。客户只引用版本 Id，下次登录读这张表的当前行。
    /// </summary>
    public class AtSystemVersionAppRelation : EntityBase, ISoftDeleted, ICreatedAt, ICreatedBy, IUpdatedAt, IUpdatedBy
    {
        /// <summary>
        /// 套餐主表Id（关联AtSystemVersion.Id）
        /// </summary>
        public long SystemVersionId { get; set; }

        /// <summary>
        /// 客户端应用Id（关联AtClientApp.Id）
        /// </summary>
        public long ClientAppId { get; set; }

        /// <summary>
        /// 当前App对应的主菜单权限掩码
        /// </summary>
        public string? MenuMask { get; set; }

        /// <summary>
        /// 当前App对应的页面权限掩码
        /// </summary>
        public string? SubPageMask { get; set; }

        /// <summary>
        /// 当前App对应的操作按钮权限掩码
        /// </summary>
        public string? ButtonMask { get; set; }

        /// <summary>
        /// 本条App权限启用状态
        /// </summary>
        public EmStatus Status { get; set; }

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTimeOffset? CreatedAt { get; set; }

        /// <summary>
        /// 创建人ID
        /// </summary>
        public long? CreatedBy { get; set; }

        /// <summary>
        /// 更新时间
        /// </summary>
        public DateTimeOffset? UpdatedAt { get; set; }

        /// <summary>
        /// 更新人ID
        /// </summary>
        public long? UpdatedBy { get; set; }

        /// <summary>
        /// 是否软删除
        /// </summary>
        public bool IsDeleted { get; set; }

        /// <summary>
        /// 删除时间
        /// </summary>
        public DateTimeOffset? DeletedAt { get; set; }
    }
}