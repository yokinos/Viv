using Viv.Momo.Enums;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Skirk.Inbox.Core
{
    /// <summary>
    /// Inbox 手写 SQL。与发件箱同一口径：列名不带引号，DDL 按 provider 分叉。
    /// </summary>
    internal static class InboxSql
    {
        private const string SqlServerDdlResource = "Viv.Outbox.Sql.InboxMessage.sql";
        private const string PostgreSqlDdlResource = "Viv.Outbox.Sql.InboxMessage.pg.sql";

        internal static string CreateTable(DatabaseSourceType source)
            => ReadResource(source == DatabaseSourceType.PostgreSQL ? PostgreSqlDdlResource : SqlServerDdlResource);

        internal static string ReadResource(string name)
        {
            using var stream = typeof(InboxSql).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Inbox SQL 资源缺失：{name}（程序集未把 Sql/*.sql 打成嵌入资源？）");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        internal const string Insert =
            """
            INSERT INTO VivInboxMessage (ServiceName, IdempotentKey, AcceptedAt)
            VALUES (@ServiceName, @IdempotentKey, @AcceptedAt)
            """;

        /// <summary>
        /// 分批清理超过保留期的行（一批一次，调用方循环到没得删为止）。
        ///
        /// 表的主键是 (ServiceName, IdempotentKey) 复合键，没有单列 Id 可拿来圈批 —— 所以不能照抄发件箱那条
        /// 「Id IN (SELECT ...)」。SQL Server 用 DELETE TOP，PostgreSQL 没有 DELETE LIMIT，
        /// 改用行值 IN 子查询。两端都落在 AcceptedAt 上，建表脚本给它配了索引。
        /// </summary>
        internal static string CleanupBatch(DatabaseSourceType source) => source switch
        {
            DatabaseSourceType.PostgreSQL =>
                """
                DELETE FROM VivInboxMessage
                WHERE (ServiceName, IdempotentKey) IN (
                    SELECT ServiceName, IdempotentKey FROM VivInboxMessage
                    WHERE AcceptedAt < @Cutoff
                    LIMIT @BatchSize
                )
                """,

            _ =>
                """
                DELETE TOP (@BatchSize) FROM VivInboxMessage
                WHERE AcceptedAt < @Cutoff
                """,
        };
    }
}
