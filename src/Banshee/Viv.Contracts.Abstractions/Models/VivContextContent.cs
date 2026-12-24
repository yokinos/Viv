using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Abstractions.Models
{
    /// <summary>
    /// 上下文原始数据模型，纯粹承载字段，无运行时存储逻辑
    /// </summary>
    public class VivContextContent
    {
        /// <summary>
        /// 登录的客户端AppId
        /// </summary>
        public long AppId { get; set; }

        /// <summary>
        /// 该App隶属的Id:有可能是TenantId 或者 OrgId 或者 CompanyId
        /// </summary>
        public long SubjectId { get; set; }

        /// <summary>
        /// 登录的用户Id
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 请求Id，用于日志记录和跟踪
        /// </summary>
        public string? TraceId { get; set; }

        /// <summary>
        /// 分布式锁持有者 Id。跨进程随信封 / 签名头传播，验签通过后才信任。
        /// </summary>
        public string? HolderId { get; set; }

        /// <summary>
        /// 克隆一份上下文，用于后台任务传递
        /// </summary>
        public VivContextContent Clone()
        {
            return new VivContextContent
            {
                AppId = AppId,
                SubjectId = SubjectId,
                UserId = UserId,
                TraceId = TraceId,
                HolderId = HolderId
            };
        }

        public bool IsEmpty()
        {
            return AppId == 0 && UserId == 0;
        }

        /// <summary>
        /// 系统租户快照：后台任务没有真实登录用户时显式声明「这是系统作业」。
        /// AppId 必须为正（Viv 里定时任务也是一个客户端）；SubjectId/UserId 为 0。
        /// 与「忘了 SetSnapshot」的全 0 缺省态区分开。
        /// </summary>
        public static VivContextContent ForSystemJob(long appId, string? traceId = null)
        {
            if (appId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(appId), "系统作业也必须有正的 AppId。");
            }

            return new VivContextContent
            {
                AppId = appId,
                SubjectId = 0,
                UserId = 0,
                TraceId = string.IsNullOrWhiteSpace(traceId) ? "viv-system-job" : traceId
            };
        }

        public override string ToString()
        {
            return $"AppId:{AppId},SubjectId:{SubjectId},UserId:{UserId},TraceId:{TraceId},HolderId:{HolderId}";
        }
    }
}
