using Viv.Delusion.Generic;
using Viv.Skirk.AsyncTask.Core;

namespace Viv.Skirk.AsyncTask
{
    /// <summary>
    /// 异步任务端口：提交 / 查询 / 取消。
    ///
    /// 提交必须发生在**业务事务内**（与业务行一起提交），否则会出现「业务回滚了、任务还在跑」的幽灵任务。
    /// </summary>
    public interface IVivAsyncTask
    {
        /// <summary>
        /// 提交一个任务，返回任务 Id。
        ///
        /// <paramref name="idempotencyKey"/> 给定时命中已有任务直接返回它的 Id（不会重复建）；
        /// 建议格式 <c>{userId}:{taskType}:{业务键}</c>。
        /// </summary>
        Task<long> EnqueueAsync<TParams>(
            string taskType,
            TParams @params,
            string? idempotencyKey = null,
            CancellationToken cancellationToken = default)
            where TParams : class;

        /// <summary>按 Id 取任务（用户查进度用；找不到返回 null）</summary>
        Task<VivAsyncTask?> GetAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>按条件查列表（"我的任务"）</summary>
        Task<PagedList<VivAsyncTask>> QueryAsync(VivAsyncTaskQuery query, CancellationToken cancellationToken = default);

        /// <summary>
        /// 请求取消。只置标记，执行方协作式退出；返回 false 表示任务已到终态、无需取消。
        /// </summary>
        Task<bool> CancelAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 按百分比上报进度（0~100）。供执行上下文之外的调用方使用（例如把实际工作投到 MQ、
        /// 由 MQ 消费端回报进度的场景）：只更新 <c>Progress / ProgressMessage</c>，
        /// 不碰状态、租约与尝试次数，也不要求调用方是当前执行方。
        ///
        /// 只对 <see cref="VivAsyncTaskStatus.Running"/> 的行生效；返回 false 表示未命中
        /// （任务不存在、已终态、<paramref name="attempt"/> 不匹配），调用方应静默忽略。
        /// 写库出错抛连接异常。
        /// </summary>
        /// <param name="taskId">任务 Id</param>
        /// <param name="percent">0~100，越界会被夹紧</param>
        /// <param name="message">进度文案，超过 200 字截断</param>
        /// <param name="attempt">
        /// 调用方看到的执行次数（<see cref="IVivAsyncTaskContext.Attempt"/>）。给定后只更新
        /// <c>Attempt</c> 相同的行，挡住重试后迟到的旧消息把新一次执行的进度改乱；不传则只判 Running。
        /// </param>
        /// <param name="cancellationToken"></param>
        Task<bool> ReportProgressAsync(
            long taskId,
            int percent,
            string? message = null,
            int? attempt = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 按"已完成/总数"上报进度。百分比与夹紧规则与 <see cref="IVivAsyncTaskContext.ReportAsync(int, int, string?, CancellationToken)"/> 一致；
        /// 其余语义同 <see cref="ReportProgressAsync(long, int, string?, int?, CancellationToken)"/>。
        /// </summary>
        /// <param name="taskId">任务 Id</param>
        /// <param name="doneCount">已完成数（超过总数会被夹到总数）</param>
        /// <param name="totalCount">总数（负数按 0 处理；为 0 时百分比为 0）</param>
        /// <param name="message">进度文案，超过 200 字截断</param>
        /// <param name="attempt">执行次数；给定后仅 Attempt 相同的行生效</param>
        /// <param name="cancellationToken"></param>
        Task<bool> ReportProgressAsync(
            long taskId,
            int doneCount,
            int totalCount,
            string? message = null,
            int? attempt = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>列表查询条件，字段为空表示不限制。</summary>
    public sealed class VivAsyncTaskQuery
    {
        public long? SubjectId { get; set; }

        public long? UserId { get; set; }

        public string? TaskType { get; set; }

        public VivAsyncTaskStatus? Status { get; set; }

        /// <summary>最多返回条数，默认 50，最大 200</summary>
        public int Limit { get; set; } = 50;

        public int PageIndex { get; set; } = 1;

        public int PageSize { get; set; } = 20;
    }
}
