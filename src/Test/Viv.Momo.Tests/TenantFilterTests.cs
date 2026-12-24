using Microsoft.EntityFrameworkCore;
using Viv.Delusion.Magic;
using Viv.Fakes;
using Viv.Momo.Core;
using Viv.Momo.Enums;
using Viv.Momo.Options;
using Viv.Contracts.Abstractions;
using Viv.Contracts.Abstractions.Enums;

namespace Viv.Momo.Tests;

/// <summary>
/// 暴露 EFAppContext.OnModelCreating 的测试子类（不接数据库，只验模型元数据）。
/// </summary>
public class ExposedEfAppContext : EFAppContext
{
    public ExposedEfAppContext(DatabaseOptions options, IVivContextAccessor? accessor)
        : base(options, accessor, DbReadWriteType.Write)
    {
    }

    public ModelBuilder BuildModel()
    {
        var modelBuilder = new ModelBuilder();
        OnModelCreating(modelBuilder);
        return modelBuilder;
    }
}

/// <summary>
/// 多租户隔离 —— 两条强制路径的纯逻辑验证：
/// 1) Dapper 路径：SqlMagic 的租户过滤（AppendTenantFilter）（经 GetDeleteSql / GetSoftDeleteSql / GetFindSqlTemplate 暴露）
/// 2) EF 路径：EFAppContext.OnModelCreating 对 ITenant 实体加全局查询过滤
/// </summary>
public class TenantFilterTests
{
    #region Dapper 路径

    [Fact]
    public void GetDeleteSql_租户实体带租户追加过滤()
    {
        var (sql, p) = SqlMagic.For(DatabaseSourceType.SqlServer).GetDeleteSql<TenantUserEntity>("users", x => x.Name == "a", tenantId: 7);

        Assert.Equal("DELETE FROM users WHERE ([Name] = @p0) AND [TenantId] = @TenantId", sql);
        Assert.Equal(7L, p["TenantId"]);
    }

    [Fact]
    public void GetDeleteSql_无请求上下文不追加()
    {
        var (sql, p) = SqlMagic.For(DatabaseSourceType.SqlServer).GetDeleteSql<TenantUserEntity>("users", x => x.Name == "a", tenantId: 0);

        Assert.Equal("DELETE FROM users WHERE ([Name] = @p0)", sql);
        Assert.DoesNotContain("TenantId", p.Keys);
    }

    [Fact]
    public void GetDeleteSql_非租户实体永不追加()
    {
        var (sql, _) = SqlMagic.For(DatabaseSourceType.SqlServer).GetDeleteSql<NonTenantEntity>("users", x => x.Name == "a", tenantId: 7);

        Assert.DoesNotContain("TenantId", sql);
    }

    [Fact]
    public void GetSoftDeleteSql_租户软删带过滤()
    {
        var (sql, p) = SqlMagic.For(DatabaseSourceType.SqlServer).GetSoftDeleteSql<SoftDeleteTenantEntity>("[users]", x => x.Name == "a", tenantId: 7);

        Assert.Equal("UPDATE [users] SET [IsDeleted] = 1, [DeletedAt] = SYSDATETIMEOFFSET() WHERE ([Name] = @p0) AND [TenantId] = @TenantId", sql);
        Assert.Equal(7L, p["TenantId"]);
    }

    [Fact]
    public void GetSoftDeleteSql_Postgres语法()
    {
        var (sql, _) = SqlMagic.For(DatabaseSourceType.PostgreSQL).GetSoftDeleteSql<SoftDeleteTenantEntity>("users", x => x.Name == "a", tenantId: 7);

        Assert.Equal("UPDATE users SET is_deleted = true, deleted_at = NOW() WHERE (name = @p0) AND tenant_id = @TenantId", sql);
    }

    #endregion

    #region EF 查询过滤元数据

    private static DatabaseOptions EntityScanOptions()
        => new()
        {
            DatabaseSource = DatabaseSourceType.SqlServer,
            EntityTypeOptions =
            [
                new FilterTypeOptions { AssemblyName = "Viv.Momo.Tests", ClassNameEndsWith = "Entity" }
            ]
        };

    /// <summary>
    /// 取该实体上的过滤器 Key。断言按 Key 而不是集合本身 —— EF Core 10 对「一条过滤器都没有」
    /// 的实体返回的是空集合而非 null，判 null 与判非 null 两边都恒真恒假，等于没测。
    /// </summary>
    private static List<string?> QueryFilterKeys(ModelBuilder model, Type entityType)
        => model.Entity(entityType).Metadata.GetDeclaredQueryFilters().Select(x => x.Key).ToList();

    [Fact]
    public void EfOnModelCreating_ITenant实体加查询过滤()
    {
        var ctx = new ExposedEfAppContext(EntityScanOptions(), new TestContextAccessor());
        var model = ctx.BuildModel();

        Assert.Contains("tenant", QueryFilterKeys(model, typeof(TenantUserEntity)));
        Assert.Contains("tenant", QueryFilterKeys(model, typeof(SoftDeleteTenantEntity)));
    }

    [Fact]
    public void EfOnModelCreating_非租户实体不加过滤()
    {
        var ctx = new ExposedEfAppContext(EntityScanOptions(), new TestContextAccessor());
        var model = ctx.BuildModel();

        Assert.Empty(QueryFilterKeys(model, typeof(NonTenantEntity)));
    }

    [Fact]
    public void EfOnModelCreating_无租户访问器不启用过滤()
    {
        var ctx = new ExposedEfAppContext(EntityScanOptions(), null);
        var model = ctx.BuildModel();

        Assert.DoesNotContain("tenant", QueryFilterKeys(model, typeof(TenantUserEntity)));
    }

    #endregion
}
