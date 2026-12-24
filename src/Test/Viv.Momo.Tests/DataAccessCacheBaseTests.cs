using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Enums;
using Viv.Contracts.Exceptions;
using Viv.Fakes;
using Viv.Momo;

namespace Viv.Momo.Tests;

public class DataAccessCacheBaseTests
{
    [Fact]
    public async Task GetCacheAsync_Redis故障_回源数据库不抛连接异常()
    {
        var sut = new CacheSut(
            TestProxy.Create<IVivContext>(),
            TestProxy.Create<IMomoDbContext>(),
            CacheDoubles.ThrowingRedis(),
            CacheDoubles.ThrowingLock(),
            new RecordingLogger());
        sut.DbValue = new TestBucket { Name = "from-db" };

        var result = await sut.GetCacheAsync(1);

        Assert.Equal("from-db", result?.Name);
        Assert.Equal(1, sut.DbCalls);
    }

    [Fact]
    public async Task GetCacheAsync_数据库故障_不误当成缓存降级不重查()
    {
        var sut = new CacheSut(
            TestProxy.Create<IVivContext>(),
            TestProxy.Create<IMomoDbContext>(),
            CacheDoubles.CacheMissRedis(),
            CacheDoubles.AcquiringLock(),
            new RecordingLogger())
        {
            DbException = new VivConnectionException(VivConnType.SqlServer, "db down")
        };

        var ex = await Assert.ThrowsAsync<VivConnectionException>(() => sut.GetCacheAsync(1));

        Assert.Equal(VivConnType.SqlServer, ex.ConnType);
        Assert.Equal(1, sut.DbCalls);
    }

    /// <summary>
    /// 缓存读得通（miss）但取锁时 Redis 挂了。取锁走 IDistributedLock，故障被包成
    /// DistributedLockException，外层那条 VivConnectionException 分支抓不到 —— 这条钉住「照样回源」。
    /// </summary>
    [Fact]
    public async Task GetCacheAsync_取锁时Redis挂_回源数据库不抛DistributedLockException()
    {
        var sut = new CacheSut(
            TestProxy.Create<IVivContext>(),
            TestProxy.Create<IMomoDbContext>(),
            CacheDoubles.CacheMissRedis(),
            CacheDoubles.ThrowingLock(),
            new RecordingLogger());
        sut.DbValue = new TestBucket { Name = "from-db" };

        var result = await sut.GetCacheAsync(1);

        Assert.Equal("from-db", result?.Name);
        Assert.Equal(1, sut.DbCalls);
    }
}
