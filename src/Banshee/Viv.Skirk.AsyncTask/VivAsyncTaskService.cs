using Viv.Delusion.Generic;
using System.Text.Json;
using Viv.Delusion.Magic;
using Viv.Log;
using Viv.Contracts.Abstractions;
using Viv.Skirk.AsyncTask.Core;
using Viv.Skirk.AsyncTask.Options;

namespace Viv.Skirk.AsyncTask
{
    /// <summary>
    /// <see cref="IVivAsyncTask"/> 的默认实现：提交 / 查询 / 取消。
    ///
    /// 提交必须发生在业务事务内 —— 走 <c>IMomoDbContext.ExecuteSqlAsync</c>，
    /// 它认得当前事务（与业务行同一个 BEGIN/COMMIT）。
    /// </summary>
    public sealed class VivAsyncTaskService : IVivAsyncTask
    {
        /// <summary>表只建一次，进程内用信号量夹住</summary>
        private static readonly SemaphoreSlim TableGate = new(1, 1);

        private static bool _tableReady;

        private readonly IVivAsyncTaskStore _store;
        private readonly ILoggerContract _logger;
        private readonly SkirkOption _option;
        private readonly IVivContext _context;
        private readonly TimeProvider _timeProvider;

        public VivAsyncTaskService(
            IVivAsyncTaskStore store,
            ILoggerContract logger,
            SkirkOption option,
            IVivContext context,
            TimeProvider? timeProvider = null)
        {
            _store = store;
            _logger = logger;
            _option = option;
            _context = context;
            _timeProvider = timeProvider ?? TimeProvider.System;
        }

        /// <summary>参数 JSON 选项：入队与执行两侧必须一致</summary>
        internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        /// <inheritdoc />
        public async Task<long> EnqueueAsync<TParams>(
            string taskType,
            TParams @params,
            string? idempotencyKey = null,
            CancellationToken cancellationToken = default)
            where TParams : class
        {
            if (string.IsNullOrWhiteSpace(taskType))
            {
                throw new ArgumentException("任务类型不能为空", nameof(taskType));
            }

            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            // 入队时刻就是后续「什么时候该被认领」的起点，必须和消费者用同一个时钟
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var task = new VivAsyncTask
            {
                Id = IdMagic.NextId(),
                SubjectId = _context.SubjectId > 0 ? _context.SubjectId : null,
                AppId = _context.AppId > 0 ? _context.AppId : null,
                UserId = _context.UserId > 0 ? _context.UserId : null,
                TaskType = taskType,
                // 给什么存什么：参数结构的兼容由业务 handler 自己负责，框架不掺和
                ParamsJson = JsonSerializer.Serialize(@params, JsonOptions),
                Status = VivAsyncTaskStatus.Pending,
                Progress = 0,
                Attempt = 0,
                MaxAttempts = Math.Max(1, _option.MaxAttempts),
                NextAttemptAt = now,
                CancelRequested = false,
                IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
                TraceId = string.IsNullOrWhiteSpace(_context.TraceId) ? null : _context.TraceId,
                CreatedAt = now,
            };

            bool inserted;
            try
            {
                inserted = await _store.InsertAsync(task, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (task.IdempotencyKey is not null && VivAsyncTaskErrors.IsUniqueViolation(ex))
            {
                // SQL Server 唯一索引冲突不会把事务打成 aborted，可以接着回查。
                // PostgreSQL 走 ON CONFLICT DO NOTHING，正常不会进到这里。
                inserted = false;
            }

            if (inserted) return task.Id;

            if (task.IdempotencyKey is null)
            {
                throw new InvalidOperationException("任务入队没有写入行");
            }

            var existingId = await _store.FindIdByIdempotencyKeyAsync(task.IdempotencyKey, cancellationToken).ConfigureAwait(false);
            if (existingId is not null) return existingId.Value;

            throw new InvalidOperationException($"幂等键冲突但未找到已有任务：{task.IdempotencyKey}");
        }

        /// <inheritdoc />
        public Task<VivAsyncTask?> GetAsync(long id, CancellationToken cancellationToken = default)
            => _store.GetAsync(id, cancellationToken);

        /// <inheritdoc />
        public async Task<PagedList<VivAsyncTask>> QueryAsync(VivAsyncTaskQuery query, CancellationToken cancellationToken = default)
            => await _store.QueryAsync(query, cancellationToken).ConfigureAwait(false);

        /// <inheritdoc />
        public async Task<bool> CancelAsync(long id, CancellationToken cancellationToken = default)
        {
            var affected = await _store.RequestCancelAsync(id, cancellationToken).ConfigureAwait(false);
            if (!affected)
            {
                _logger.Warning("取消任务失败（已到终态或不存在）：{0}", id);
            }

            return affected;
        }

        /// <inheritdoc />
        public Task<bool> ReportProgressAsync(
            long taskId,
            int percent,
            string? message = null,
            int? attempt = null,
            CancellationToken cancellationToken = default)
            => _store.ReportProgressAsync(
                taskId,
                Math.Clamp(percent, 0, 100),
                null,
                null,
                TrimMessage(message),
                attempt,
                cancellationToken);

        /// <inheritdoc />
        public Task<bool> ReportProgressAsync(
            long taskId,
            int doneCount,
            int totalCount,
            string? message = null,
            int? attempt = null,
            CancellationToken cancellationToken = default)
        {
            var total = Math.Max(0, totalCount);
            var done = Math.Clamp(doneCount, 0, total);
            var percent = total <= 0 ? 0 : (int)Math.Round(done * 100d / total, MidpointRounding.AwayFromZero);

            return _store.ReportProgressAsync(
                taskId,
                Math.Clamp(percent, 0, 100),
                total,
                done,
                TrimMessage(message),
                attempt,
                cancellationToken);
        }

        private static string? TrimMessage(string? message)
            => message is null ? null : (message.Length <= 200 ? message : message[..200]);

        /// <summary>首次使用前确保表存在。建表失败直接抛 —— 后续入队本来也一定失败。</summary>
        private async Task EnsureTableAsync(CancellationToken cancellationToken)
        {
            if (_tableReady || !_option.AutoCreateTable) return;

            await TableGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_tableReady) return;

                await _store.EnsureTableAsync(cancellationToken).ConfigureAwait(false);
                _tableReady = true;
            }
            finally
            {
                TableGate.Release();
            }
        }
    }
}
