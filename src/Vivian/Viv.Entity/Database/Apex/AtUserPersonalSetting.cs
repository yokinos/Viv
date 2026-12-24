using System;
using System.Collections.Generic;
using System.Text;
using Viv.Contracts.Abstractions.Models;
using Viv.Momo.Base;
using Viv.Momo.Interface;

namespace Viv.Entity.Database.Apex
{
    /// <summary>
    /// 用户个性化设置
    /// </summary>
    public class AtUserPersonalSetting : EntityBase, ISoftDeleted, ICreatedAt, ICreatedBy, IUpdatedAt, IUpdatedBy
    {
        /// <summary>
        /// 所属用户域Id master 用户查看<see cref="VivSubject.PlatformId"/>
        /// </summary>
        public long SubjectId { get; set; }

        /// <summary>
        /// 用户Id
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 设置类型
        /// </summary>
        public int SettingType { get; set; }

        /// <summary>
        /// 设置key
        /// </summary>
        public string? SettingKey { get; set; }

        /// <summary>
        /// 设置值
        /// </summary>
        public string? SettingValue { get; set; }

        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }
    }

}
