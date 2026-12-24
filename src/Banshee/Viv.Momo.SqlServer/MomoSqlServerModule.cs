using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Viv.Momo.Dialect;
using Viv.Momo.Enums;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Momo.SqlServer;

public static class MomoSqlServerModule
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        MomoProviderCatalog.RegisterDialect(DatabaseSourceType.SqlServer, new SqlServerDialect());
        MomoProviderCatalog.RegisterEf(DatabaseSourceType.SqlServer, (builder, connectionString, tracking) =>
        {
            // SQL Server 保持 CLR PascalCase（[AtUser]/[TenantId]），与 SqlServerDialect / SchemaSynchronizer 一致。
            builder.UseSqlServer(connectionString, x => x.EnableRetryOnFailure())
                .UseQueryTrackingBehavior(tracking);
        });
    }
}
