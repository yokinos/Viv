using Viv.Delusion.Generic;
using Viv.Fakes;
using Viv.Skirk.AsyncTask;
using Viv.Skirk.AsyncTask.Core;
using Viv.Skirk.AsyncTask.Options;

namespace Viv.Skirk.Tests;

/// <summary>
/// <see cref="IVivAsyncTask.ReportProgressAsync(long, int, string?, int?, CancellationToken)"/> 公开进度上报：
/// 入参归一（夹紧、截断）与返回值透传；状态/Attempt 守卫在 SQL 层，由 <c>VivAsyncTaskSqlTests</c> 钉住。
/// </summary>
public class VivAsyncTaskProgressTests
{
    [Fact]
    public async Task 百分比上报_越界夹紧文案截断且Attempt透传()
    {
        var store = new ProgressStore();
        var service = NewService(store);

        var affected = await service.ReportProgressAsync(42, 150, new string('x', 250), attempt: 3);

        Assert.True(affected);
        Assert.Equal(42, store.LastId);
        Assert.Equal(100, store.LastProgress);
        Assert.Null(store.LastTotalCount);
        Assert.Null(store.LastDoneCount);
        Assert.Equal(200, store.LastMessage!.Length);
        Assert.Equal(3, store.LastAttempt);

        await service.ReportProgressAsync(42, -5);
        Assert.Equal(0, store.LastProgress);
        Assert.Null(store.LastMessage);
        Assert.Null(store.LastAttempt);
    }

    [Fact]
    public async Task 完成数上报_算百分比并夹紧计数()
    {
        var store = new ProgressStore();
        var service = NewService(store);

        await service.ReportProgressAsync(7, 1, 3, "进行中");

        Assert.Equal(33, store.LastProgress);
        Assert.Equal(3, store.LastTotalCount);
        Assert.Equal(1, store.LastDoneCount);
        Assert.Equal("进行中", store.LastMessage);

        // 完成数超过总数：两者都夹到总数
        await service.ReportProgressAsync(7, 10, 5);
        Assert.Equal(100, store.LastProgress);
        Assert.Equal(5, store.LastTotalCount);
        Assert.Equal(5, store.LastDoneCount);

        // 总数为 0 / 负数：百分比 0、计数归零
        await service.ReportProgressAsync(7, 3, -1);
        Assert.Equal(0, store.LastProgress);
        Assert.Equal(0, store.LastTotalCount);
        Assert.Equal(0, store.LastDoneCount);
    }

    [Fact]
    public async Task 未命中_返回false不抛()
    {
        var store = new ProgressStore { ProgressResult = false };
        var service = NewService(store);

        Assert.False(await service.ReportProgressAsync(99, 10));
        Assert.False(await service.ReportProgressAsync(99, 1, 2));
    }

    private static VivAsyncTaskService NewService(ProgressStore store)
        => new(store, new RecordingLogger(), new SkirkOption { AutoCreateTable = false }, new TestContext());

    private sealed class ProgressStore : IVivAsyncTaskStore
    {
        public bool ProgressResult { get; set; } = true;

        public long LastId { get; private set; }

        public int LastProgress { get; private set; }

        public int? LastTotalCount { get; private set; }

        public int? LastDoneCount { get; private set; }

        public string? LastMessage { get; private set; }

        public int? LastAttempt { get; private set; }

        public Task<bool> ReportProgressAsync(long id, int progress, int? totalCount, int? doneCount, string? message, int? attempt = null, CancellationToken cancellationToken = default)
        {
            LastId = id;
            LastProgress = progress;
            LastTotalCount = totalCount;
            LastDoneCount = doneCount;
            LastMessage = message;
            LastAttempt = attempt;
            return Task.FromResult(ProgressResult);
        }

        public Task EnsureTableAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<VivAsyncTask?> GetAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<VivAsyncTask?>(null);

        public Task<long?> FindIdByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult<long?>(null);

        public Task<bool> InsertAsync(VivAsyncTask task, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<PagedList<VivAsyncTask>> QueryAsync(VivAsyncTaskQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult(new PagedList<VivAsyncTask>(1, 1));

        public Task<bool> RequestCancelAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<List<VivAsyncTask>> ClaimBatchAsync(int batchSize, string leaseOwner, DateTime now, DateTime leaseUntil, CancellationToken cancellationToken = default)
            => Task.FromResult(new List<VivAsyncTask>());

        public Task<bool> RenewLeaseAsync(long id, string leaseOwner, DateTime leaseUntil, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> ReleaseExpiredLeasesAsync(DateTime now, DateTime expireAt, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> CompleteAsync(long id, string leaseOwner, string? resultJson, DateTime now, DateTime expireAt, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> ReleaseAsync(long id, string leaseOwner, DateTime now, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> FailAsync(long id, string leaseOwner, VivAsyncTaskStatus status, string? errorMessage, DateTime? nextAttemptAt, DateTime now, DateTime? expireAt, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> MarkCanceledAsync(long id, string leaseOwner, DateTime now, DateTime expireAt, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool?> IsCancelRequestedAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<bool?>(null);

        public Task<bool> CleanupAsync(int batchSize, DateTime now, CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }
}
