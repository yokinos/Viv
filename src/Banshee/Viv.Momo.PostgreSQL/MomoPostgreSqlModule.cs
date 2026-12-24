using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Viv.Momo.Dialect;
using Viv.Momo.Enums;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Momo.PostgreSQL;

public static class MomoPostgreSqlModule
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        MomoProviderCatalog.RegisterDialect(DatabaseSourceType.PostgreSQL, new PostgresDialect());
        MomoProviderCatalog.RegisterEf(DatabaseSourceType.PostgreSQL, (builder, connectionString, tracking) =>
        {
            builder.UseNpgsql(connectionString, x => x.EnableRetryOnFailure())
                .UseQueryTrackingBehavior(tracking)
                .UseSnakeCaseNamingConvention();
        });
    }
}
