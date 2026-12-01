using System;
using System.ComponentModel.DataAnnotations;
using Viv.Entity.Enums;
using Viv.Momo.Base;
using Viv.Momo.Interface;

namespace Viv.Entity.Database.Apex
{
    /// <summary>
    /// 系统售卖版本主表（平台统一制定）。
    ///
    /// <para><b>版本只由运营平台定义</b>，代理商不能自己造版本 —— 要定制就向平台购买新版本。
    /// 代理能卖哪些版本由 <see cref="AtOrgSystemVersion"/> 决定。
    /// 客户能用哪些应用，由 <see cref="AtSystemVersionAppRelation"/> 的当前行决定。</para>
    ///
    /// <para><b>版本可以改，改完立即生效</b>：名称、价格、状态、绑定的应用都改当前这一行。
    /// 租户和公司只存版本 Id，登录时再读关联表。
    /// 停用版本或拿掉某个应用，已经买了这个版本的客户马上失去对应应用，不另存一份掩码。
    /// 编码会进合同与续费记录，发出后不要改。</para>
    /// </summary>
    public class AtSystemVersion : EntityBase, ISoftDeleted, ICreatedAt, ICreatedBy, IUpdatedAt, IUpdatedBy
    {
        /// <summary>
        /// 版本套餐名称
        /// </summary>
        [StringLength(100)]
        public string? Name { get; set; }

        /// <summary>
        /// 套餐唯一编码（如 <c>basic</c> / <c>pro-2026</c>），全局唯一。
        /// 合同、续费、工单都按它对齐 —— 一旦发出不要再改。
        /// </summary>
        [StringLength(64)]
        public string? Code { get; set; }

        /// <summary>
        /// 建议零售价（单位：分）。<b>不是成交价</b> —— 代理卖多卖少是商业条款，
        /// 实际价格走合同/订单，别往这张表里塞。
        /// </summary>
        public long Price { get; set; }

        /// <summary>
        /// 套餐有效期天数，0=永久有效
        /// </summary>
        public int ValidDays { get; set; }

        /// <summary>
        /// 套餐介绍
        /// </summary>
        [StringLength(2000)]
        public string? Description { get; set; }

        /// <summary>
        /// 套餐状态 0停用 1启用
        /// </summary>
        public EmStatus Status { get; set; }

        /// <summary>
        /// 备注
        /// </summary>
        [StringLength(500)]
        public string? Remark { get; set; }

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
        /// 是否删除
        /// </summary>
        public bool IsDeleted { get; set; }

        /// <summary>
        /// 删除时间
        /// </summary>
        public DateTimeOffset? DeletedAt { get; set; }
    }
}