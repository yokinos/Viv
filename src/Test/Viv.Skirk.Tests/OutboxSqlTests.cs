using System.Text.RegularExpressions;
using Viv.Momo.Enums;
using Viv.Skirk.Outbox.Core;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Skirk.Tests;

/// <summary>
/// 手写 SQL 的静态检查。跑不了真库（CI 没有数据库），但几件「写错了必炸」的事能在字符串上钉死。
/// </summary>
public class OutboxSqlTests
{
    public static TheoryData<DatabaseSourceType> Sources =>
        new() { DatabaseSourceType.SqlServer, DatabaseSourceType.PostgreSQL };

    [Theory]
    [MemberData(nameof(Sources))]
    public void 建表脚本_能读到且是幂等的(DatabaseSourceType source)
    {
        var ddl = OutboxSql.CreateTable(source);

        Assert.False(string.IsNullOrWhiteSpace(ddl));

        // 多实例同时启动会各跑一次建表 —— 不幂等就是启动即炸
        var idempotent = ddl.Contains("IF OBJECT_ID", StringComparison.OrdinalIgnoreCase)
                         || ddl.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase);
        Assert.True(idempotent, "建表脚本没有幂等守卫");
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void 建表脚本_表名与全部列名都对得上(DatabaseSourceType source)
    {
        var ddl = OutboxSql.CreateTable(source);

        Assert.Contains("VivOutboxMessage", ddl);
        foreach (var column in Columns)
        {
            Assert.Contains(column, ddl);
        }
    }

    [Fact]
    public void 建表脚本_表名与列名一律不带引号()
    {
        foreach (var source in new[] { DatabaseSourceType.SqlServer, DatabaseSourceType.PostgreSQL })
        {
            var ddl = OutboxSql.CreateTable(source);

            // 带引号的话 PG 会保留大小写、SqlServer 未必 —— 同一份逻辑在两端漂移。
            // 不带引号才有「PG 折叠成小写、SqlServer 不区分」的天然一致。
            Assert.DoesNotContain("\"VivOutboxMessage\"", ddl);
            Assert.DoesNotContain("[VivOutboxMessage]", ddl);
            Assert.DoesNotContain("VivOutboxMessage\"", ddl);
        }
    }

    [Fact]
    public void 建表脚本_两种provider真的不一样()
    {
        // 防止哪天「顺手统一」成一份，把 TIMESTAMPTZ / TINYINT 这类方言差异一起抹掉
        Assert.NotEqual(
            OutboxSql.CreateTable(DatabaseSourceType.SqlServer),
            OutboxSql.CreateTable(DatabaseSourceType.PostgreSQL));
    }

    [Fact]
    public void 插入语句_显式给Id_不依赖IDENTITY回填()
    {
        var sql = OutboxSql.Insert;

        Assert.Contains("@Id", sql);
        Assert.StartsWith("INSERT INTO VivOutboxMessage", sql, StringComparison.OrdinalIgnoreCase);

        // Id 由 IdMagic.NextId() 生成，所以 INSERT 不能漏掉它
        var columns = sql[sql.IndexOf('(')..sql.IndexOf(')')];
        Assert.Contains("Id", columns);
    }

    [Fact]
    public void 插入语句_Status与RetryCount由参数给_不在SQL里写死()
    {
        Assert.Contains("@Status", OutboxSql.Insert);
        Assert.Contains("@RetryCount", OutboxSql.Insert);

        // LeaseUntil / SentAt / LastError 入队时必须是 NULL
        Assert.Contains("NULL", OutboxSql.Insert);
    }

    [Fact]
    public void 状态回写_只改仍持有这次租约的Processing行()
    {
        foreach (var sql in new[] { OutboxSql.MarkSent, OutboxSql.MarkPending, OutboxSql.MarkFailed })
        {
            Assert.Contains("Status = 1", sql);
            Assert.Contains("LeaseUntil = @LeaseUntil", sql);
        }
    }

    [Fact]
    public void 释放过期租约_只碰Processing且只碰已过期的()
    {
        var sql = OutboxSql.ReleaseExpiredLeases;

        Assert.Contains("Status = 1", sql);           // 只认 Processing
        Assert.Contains("LeaseUntil <= @Now", sql);   // 只认已过期
        Assert.Contains("Status = 0", sql);           // 退回 Pending
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void 认领SQL_是原子认领而不是先查后改(DatabaseSourceType source)
    {
        var sql = OutboxSql.ClaimBatch(source);

        // 一条语句里完成「占住 + 改状态」。拆成先查再改的两次往返，两个实例会各投一遍。
        // PostgreSQL 的 FOR UPDATE 也含 UPDATE 这个词，不能算成第二次更新。
        var updates = Regex.Count(sql, @"\bUPDATE\b", RegexOptions.IgnoreCase)
                      - Regex.Count(sql, @"\bFOR\s+UPDATE\b", RegexOptions.IgnoreCase);
        Assert.Equal(1, updates);
        if (source == DatabaseSourceType.PostgreSQL)
        {
            Assert.StartsWith("UPDATE VivOutboxMessage", sql, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Contains("UPDLOCK", sql);
            Assert.Contains("ROWLOCK", sql);
            Assert.Contains("WHERE target.Status = 0", sql);
        }

        // 认领的同时就盖上租约，否则崩溃后这批行永远卡在 Processing
        Assert.Contains("LeaseUntil = @LeaseUntil", sql);
        Assert.Contains("Status = 1", sql);
    }

    [Fact]
    public void 认领SQL_SqlServer用READPAST_PostgreSQL用SKIP_LOCKED()
    {
        var sqlServer = OutboxSql.ClaimBatch(DatabaseSourceType.SqlServer);
        var postgreSql = OutboxSql.ClaimBatch(DatabaseSourceType.PostgreSQL);

        Assert.Contains("READPAST", sqlServer);
        Assert.Contains("UPDLOCK", sqlServer);
        Assert.DoesNotContain("SKIP LOCKED", sqlServer);

        Assert.Contains("FOR UPDATE SKIP LOCKED", postgreSql);
        Assert.DoesNotContain("READPAST", postgreSql);
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void 认领SQL_带批大小与到期条件(DatabaseSourceType source)
    {
        var sql = OutboxSql.ClaimBatch(source);

        Assert.Contains("@BatchSize", sql);
        Assert.Contains("Status = 0", sql);          // 只认 Pending
        Assert.Contains("NextRetryAt <= @Now", sql); // 退避未到期的不能碰
    }

    [Fact]
    public void 认领SQL_两种provider都返回全部列并显式对齐列名()
    {
        var sqlServer = OutboxSql.ClaimBatch(DatabaseSourceType.SqlServer);
        var postgreSql = OutboxSql.ClaimBatch(DatabaseSourceType.PostgreSQL);

        Assert.Contains("OUTPUT inserted.", sqlServer);
        Assert.Contains("RETURNING", postgreSql);

        foreach (var source in new[] { DatabaseSourceType.SqlServer, DatabaseSourceType.PostgreSQL })
        {
            var sql = OutboxSql.ClaimBatch(source);
            foreach (var column in Columns)
            {
                // 每一列都显式对齐（inserted.X AS X / X AS "X"）：
                // 不把「Dapper 的列名映射在两种 provider 下是否一致」这个问题留到运行期
                Assert.Contains($"{column} AS", sql);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void 清理SQL_只删已发送且超保留期的(DatabaseSourceType source)
    {
        var sql = OutboxSql.CleanupBatch(source);

        Assert.StartsWith("DELETE FROM VivOutboxMessage", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Status = 2", sql);                      // 只删 Sent
        Assert.Contains("SentAt IS NOT NULL", sql);
        Assert.Contains("SentAt < @Cutoff", sql);

        // 必须分批：一把 DELETE 全表在积压时会长时间锁表
        Assert.Contains("@BatchSize", sql);
    }

    [Fact]
    public void 清理SQL_不会误删未发送与失败的行()
    {
        foreach (var source in new[] { DatabaseSourceType.SqlServer, DatabaseSourceType.PostgreSQL })
        {
            var sql = OutboxSql.CleanupBatch(source);

            // Failed(3) 是等人工介入的，删掉等于把问题一起删了
            Assert.DoesNotContain("Status = 3", sql);
            Assert.DoesNotContain("Status = 0", sql);
            Assert.DoesNotContain("Status = 1", sql);
        }
    }

    [Fact]
    public void 深度查询_只统计Pending和Failed()
    {
        Assert.Contains("Status = 0", OutboxSql.CountDepth);
        Assert.Contains("Status = 3", OutboxSql.CountDepth);
        Assert.Contains("VivOutboxMessage", OutboxSql.CountDepth);
        Assert.DoesNotContain("Status = 1", OutboxSql.CountDepth);
        Assert.DoesNotContain("Status = 2", OutboxSql.CountDepth);
    }

    [Fact]
    public void 资源缺失_抛带资源名的异常而不是静默返回空串()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OutboxSql.ReadResource("Viv.Outbox.Sql.NoSuch.sql"));

        Assert.Contains("Viv.Outbox.Sql.NoSuch.sql", ex.Message);
    }

    /// <summary>
    /// 入队语句里的每个 <c>@参数</c> 都必须由 <see cref="OutboxRepository.BuildInsertParameters"/> 给出。
    ///
    /// Dapper 不会替我们补参：SQL 里写了、参数对象里没有，就是**每次入队都抛**
    /// （SqlServer「必须声明标量变量"@X"」/ PG 参数不存在），而不是某一列写空。
    /// 仓库里没有连真库的测试基座，所以这条只能在字符串层面钉死 ——
    /// TraceId 列后加时就漏过一次，`OutboxStoreTests` 走的是替身仓储，抓不到。
    /// </summary>
    [Fact]
    public void 入队语句里的参数_参数对象一个都不能少()
    {
        var required = Regex.Matches(OutboxSql.Insert, @"@(\w+)")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var supplied = OutboxRepository.BuildInsertParameters(new VivOutboxMessage())
            .GetType()
            .GetProperties()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Empty(required.Except(supplied));
    }

    /// <summary>
    /// 表里全部列 —— 建表脚本与认领 SQL 两条一致性断言都遍历它。
    /// 加列时忘了同步加进来，那两条断言对新列整个是空的，编译通过、跑起来照样绿。
    /// </summary>
    private static readonly string[] Columns =
    [
        "Id", "MessageId", "EventType", "Payload", "Status", "RetryCount",
        "NextRetryAt", "LeaseUntil", "OccurredAt", "SentAt", "LastError",
        "TraceId",
    ];
}
