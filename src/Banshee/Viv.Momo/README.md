# Viv.Momo 家族

数据访问层。EF Core 和 Dapper 走同一条连接、同一份方言、同一套读过滤器。
业务侧注入 `IMomoDbContext`，不自己 new `DbContext`。方言与 EF provider 按数据库拆成两个子工程，
父工程不引 EF 数据库提供程序（仍保留 `Npgsql` / `Microsoft.Data.SqlClient` 裸驱动，供 Dapper 与连接使用）。

**目录**：[定位与边界](#1-定位与边界) · [工程与代码结构](#2-工程与代码结构) · [两条路径](#3-两条路径) ·
[读过滤器](#4-读过滤器) · [读写分离与事务](#5-读写分离与事务) · [表结构同步](#6-表结构同步) ·
[配置](#7-配置) · [接入](#8-接入) · [可观测性](#9-可观测性) · [常见坑](#10-常见坑) · [测试](#11-测试)

---

## 1. 定位与边界

**做**：实体 CRUD、表达式查询、手写 SQL、分页、标量、批量写、读写分离、租户过滤、软删除、
本地事务、按实体对比并生成 DDL。

**不做**：

| 不做的事 | 原因 |
|---|---|
| 不在启动时建表 | `SyncTableAsync` 只在显式调用时跑。Toolbox 的 `initviv` 才会触发 |
| 不生成索引 | 同步器只加表、加列。唯一索引要手写 DDL |
| 不改已有列 | `allowAlterColumn` 默认关。改类型、改可空性是另一次显式调用 |
| 不按 `HistoryTable` 归档 | 这个特性还在，同步器和查询都不读它 |
| 不给手写 SQL 补过滤条件 | `PageAsync` / `FindList<T>(sql)` 原样执行。条件写在 SQL 里 |
| 不把「影响 0 行」当成故障 | 写操作返回 `false` 只表示 0 行或入参无效。连不上抛 `VivConnectionException` |

一句话：**Momo 管「这条语句打到哪台库、带上哪些默认条件」，不管「表该不该有索引、数据该不该归档」。**

`DatabaseOption.IsEnabled = false` 时，依赖库的 Outbox、Skirk、Inbox 一起停。它们都以库为前置。

---

## 2. 工程与代码结构

| 工程 | 文件数 | 放什么 | 引用要点 |
|---|---|---|---|
| `Viv.Momo` | 40 | 上下文、CRUD/查询/批量/事务/过滤器/同步器、`ISqlDialect` 契约与登记处 | `Viv.Contracts`、`Viv.Delusion`、`Viv.Log`、`Viv.Redis`、EF Core、Dapper、Npgsql、SqlClient |
| `Viv.Momo.SqlServer` | 7 | `SqlServerDialect`、`MomoSqlServerModule`、T-SQL 解析（分页/脚本） | `Viv.Momo`、`Microsoft.EntityFrameworkCore.SqlServer`、`ScriptDom` |
| `Viv.Momo.PostgreSQL` | 2 | `PostgresDialect`、`MomoPostgreSqlModule` | `Viv.Momo`、`Npgsql.EntityFrameworkCore.PostgreSQL`、`EFCore.NamingConventions` |

```
Viv.Momo/（父工程）
├── Core/            MomoDatabase / MomoDatabaseContext、EFAppContext、工厂、模型缓存键、查询拦截器
├── Base/            DataAccessBase、DataAccessCacheBase（Cache-Aside，缓存走 Viv.Redis）、EntityBase
├── Dialect/         ISqlDialect 契约；实现分别在 Viv.Momo.PostgreSQL / Viv.Momo.SqlServer
├── MomoProviderCatalog.cs  方言与 EF provider 登记处（子模块加载时注册）
├── DataFilter/      租户、软删除，以及按调用关掉的开关
├── Sync/            SchemaSynchronizer：扫实体、对比、出 DDL
├── Converter/       表达式转 SQL（ExpressionToSqlConverter、SqlExpressionVisitor）
├── Attributes/      HistoryTableAttribute
├── Interface/       IEntity、ITenant、ISoftDeleted、审计与缓存桶
├── Enums/           DbReadWriteType
├── Options/         DatabaseOptions
├── IMomoDbContext.cs / MomoMetrics.cs / SqlMagic.cs / QueryTelemetry.cs
└── DefaultDatabaseOptionsProvider 等（Core/）

Viv.Momo.SqlServer/      MomoSqlServerModule（[ModuleInitializer] 登记方言 + EF 配置）、SqlServerDialect、
                         MssqlSqlAnalyzer、MssqlSqlScriptGenerator、TSqlAnalysis、TSqlQueryParser、MomoExtension
Viv.Momo.PostgreSQL/     MomoPostgreSqlModule（[ModuleInitializer] 登记方言 + EF 配置）、PostgresDialect
```

| 类型 | 职责 | 生命周期 |
|---|---|---|
| `IMomoDbContext` | 全部读写入口。实现是 `MomoDatabaseContext` | Scoped |
| `IMomoDbContextFactory` | 需要另开一个上下文时用 | Scoped |
| `ISqlDialect` | 物理名、引用符、CRUD 与分页模板。连接的属性，不是调用参数 | 跟上下文走 |
| `IDataFilter` | `Disable<TFilter>()`。状态在 `AsyncLocal`，实例无状态 | 单例 |
| `ITransactionKernel` | `MomoTransactionAdapter`，把 Momo 的事务交给工作单元（类型与适配器在 `Viv.Engine/UnitOfWork`） | Scoped，必须和 `IMomoDbContext` 同一个实例 |
| `DataAccessBase` | 仓储基类，只收上下文、`IVivContext`、日志 | Scoped |
| `DataAccessCacheBase<T>` | 缓存优先，未命中加锁回源。Redis 挂了回源数据库 | Scoped |
| `QueryTelemetry` | 慢查询阈值和 `db.query` span 的唯一判据 | 跟上下文走 |

仓储继承 `DataAccessBase` 即可。要缓存的继承 `DataAccessCacheBase<T>`，实现 `GetDbAsync`，
桶类型实现 `ICacheBucket`（键和过期时间）。

### 2.1 方言子工程的登记与加载

- 两个子模块各自在 `[ModuleInitializer]` 中调用 `MomoProviderCatalog.RegisterDialect(...)` 与 `RegisterEf(...)`：
  SQL Server 注册 `UseSqlServer(...).UseQueryTrackingBehavior(...)`（保持 CLR PascalCase），PostgreSQL 注册
  `UseNpgsql(...).UseQueryTrackingBehavior(...).UseSnakeCaseNamingConvention()`。
- `MomoProviderCatalog.Dialect(source)` / `ConfigureEf(...)` 在未登记时按程序集名尝试 `Assembly.Load`，失败再在输出目录里加载
  `Viv.Momo.SqlServer.dll` / `Viv.Momo.PostgreSQL.dll` 并主动运行模块构造器。测试/宿主把子模块 DLL 放输出目录即可；
  `Viv.Engine` 已引用两个方言工程，正常宿主天然满足。
- 新增数据库方言 = 新子工程实现 `ISqlDialect` + 模块登记，不改父工程的数据访问入口。
- `DatabaseSourceType` 枚举在 `Viv.Contracts.Abstractions.Enums`（`SqlServer = 0`、`PostgreSQL = 1`），Contracts/Momo/Engine/Nana 共用。

---

## 3. 两条路径

```
IMomoDbContext
  ├─ 表达式 / Find(id) / 小批量写  → EF（全局过滤器生效）
  └─ 手写 SQL / 大批量写           → Dapper（同一条连接、同一个事务）
```

批量写以 **200** 为界（`EFMaxCount`）：少于 200 走 EF，达到 200 走 Dapper。
分流记在 `viv.momo.batch.path`，`path` 取 `ef` 或 `dapper`，`op` 取 `insert` / `update` / `delete`。

方言在 `MomoDatabase` 构造时按 `DatabaseOptions.DatabaseSource` 经 `MomoProviderCatalog` 选定：

| | SQL Server | PostgreSQL |
|---|---|---|
| 物理名 | 保持 PascalCase | snake_case |
| 引用符 | `[Name]` | `"name"` |
| 布尔字面量 | `0` / `1` | `false` / `true` |

实体实现 `IEntity`，主键是 `long Id`。可选标记：

| 接口 | 作用 |
|---|---|
| `ITenant` | 读过滤 `TenantId = 当前主体` |
| `ISoftDeleted` | 读过滤掉 `IsDeleted = true`。软删写 `DeletedAt` |
| `ICreatedAt` / `IUpdatedAt` | 自动盖时间 |
| `ICreatedBy` / `IUpdatedBy` | 自动盖当前用户 |

`IsAutoSetDefaultValue(false)` 关掉自动盖章。用户和租户都是调用时从 `IVivContext` 读，
不在构造时冻结——Wolverine 先构造上下文再 `SetSnapshot`，构造时记下的值会整条消息都是 0。

`FindScalarWriteAsync` 强制走写连接。语句本身是 `UPDATE … OUTPUT` / `RETURNING` 时，
读连接可能是只读从库。

---

## 4. 读过滤器

清单在 `MomoDataFilters.All`，顺序就是 SQL 条件的拼接顺序：先租户，后软删除。
加一条过滤器，除了实现类，只改这一处。

| | 作用范围 | 没有上下文时 |
|---|---|---|
| `TenantDataFilter` | 实现了 `ITenant` 的实体 | **不过滤**。不知道是谁就别猜，免得后台任务被静默改坏 |
| `SoftDeletedFilter` | 实现了 `ISoftDeleted` 的实体 | **照样过滤**。删了就是删了，后台任务也不该看见 |

HTTP 请求由 `VivContextMiddleware` 保证有上下文，所以请求侧跨租户读仍被拦住。
平台主体（`VivSubject.PlatformId`）不加租户条件。

生效的入口：LINQ、EF 的 `Find`、框架按主键拼出来的 `Find<T>(id)`。
手写 SQL 不经过这张表，`IsDeleted = 0` 和 `TenantId` 要自己写。

临时关掉，用完恢复。嵌套时内层释放不会把外层一起打开：

```csharp
using (_dataFilter.Disable<SoftDeletedFilter>())
{
    var gone = await _db.FindAsync<AtUser>(id);
}
```

---

## 5. 读写分离与事务

`IsReadWriteSplit = false` 时，读和写都打主库。
打开之后，`GetEFContext(DbReadWriteType.Read)` 和默认查询走从库；写、事务、`FindScalarWriteAsync` 走主库。
从库列表空着时，读也会回到主库。

同一个 `IMomoDbContext` 里，读上下文和写上下文各缓存一个。Dapper 的事务句柄来自这个上下文的连接，
每次换新实例，开的和提交的就不是同一个事务。工作单元的适配器因此必须和它同为 Scoped。

```csharp
await _db.ExecuteInTransactionAsync(async ct =>
{
    await _db.InsertAsync(order, ct);
    await _db.ExecuteSqlAsync(stockSql, stockArgs, ct);
});
```

连接上已经挂着事务时，Dapper 必须带上 `AmbientTransaction`。SQL Server 会拒绝「连接有事务、命令没带事务句柄」。

`ChangeTenant(tenantId)` 只改这个上下文实例，不改请求上的 `IVivContext`。

---

## 6. 表结构同步

`SchemaSynchronizer` 用 `EntityTypeOptions` 扫实现了 `IEntity` 的类型，再对 `INFORMATION_SCHEMA` 做差，生成 DDL。

```csharp
await _db.SyncTableAsync(allowDrop: false, allowAlterColumn: false);
```

| 参数 | 默认 | 打开之后 |
|---|---|---|
| `allowDrop` | `false` | 允许删实体里已经没有的列 |
| `allowAlterColumn` | `false` | 允许改已有列的类型和可空性 |
| 非主键可空 | `true` | 除主键外全部 `NULL`。设 `false` 才按 CLR 可空性和 `[Required]` 判断 |

同步器不建索引，也不在宿主启动路径上。

---

## 7. 配置

`VivOptions:DatabaseOption`（`DatabaseOptions`，`Viv.Momo.Options`）。节点写成 `null` 或 `IsEnabled: false` 都不装。

| 配置项 | 默认 | 说明 |
|---|---|---|
| `IsEnabled` | `true` | 关掉后 Outbox / Skirk / Inbox 一起停 |
| `DatabaseSource` | `PostgreSQL`（1） | `DatabaseSourceType`：`SqlServer = 0`，`PostgreSQL = 1` |
| `IsReadWriteSplit` | `false` | 从库只在打开后使用 |
| `MasterConnectionString` | 空 | 无论是否分离，主库都要有。空串会在首次使用时报错 |
| `SlaveConnectionStrings` | `[]` | 分离时的从库 |
| `Timeout` | 30 秒 | 命令超时 |
| `EntityTypeOptions` | `[]` | 实体扫描范围。空则同步器扫不到任何类型 |
| `SlowQueryThresholdMs` | 1000 | 超过记 Warning 并计入 `viv.momo.query.slow`。`0` 或负数关掉 |

凭据不入库。本地放 `appsettings.Development.json`，生产用 `VivOptions__DatabaseOption__MasterConnectionString`。

---

## 8. 接入

`AddViv` 在 `DatabaseOption` 启用时注册，业务不用再调一次。方言子工程由 `MomoProviderCatalog` 按需加载（见 §2.1）。

```csharp
public class UserRepository : DataAccessBase
{
    public UserRepository(IVivContext context, IMomoDbContext db, ILoggerContract logger)
        : base(context, db, logger) { }

    public Task<AtUser?> FindAsync(long id) => _dbContext.FindAsync<AtUser>(id);
}
```

仓储按 `Repository` 后缀扫描注册为 Scoped。漏了 `IDependency`、又不在扫描范围内的，启动自检会点名抛出。

---

## 9. 可观测性

指标 Meter 名 **`Viv.Momo`**（`MomoMetrics`）。span 名固定 `db.query`，命令种类走 `op` 标签。

| 指标 | 标签 | 读法 |
|---|---|---|
| `viv.momo.query.duration` | `path`, `op` | 单条命令耗时，毫秒。超时和断连也记 |
| `viv.momo.query.slow` | `path`, `op` | 超过 `SlowQueryThresholdMs` 的次数 |
| `viv.momo.errors` | `type` | 收口在 `WrapDatabaseException` |
| `viv.momo.batch.path` | `path`, `op` | 批量写走了 EF 还是 Dapper |

`path` 取 `ef` 或 `dapper`。`op` 取 `reader` / `nonquery` / `scalar` / `page`，
Dapper 批量写另有 `insert` / `update` / `delete`。一次 `PageAsync` 是两条样本（count 与 list）。

慢查询日志里的 SQL 截到 200 个字符。日志是给人扫的，不是给回放用的。

---

## 10. 常见坑

**「手写分页把别的租户查出来了」**
`PageAsync` 不追加租户和软删除。条件写进 SQL。表达式查询和 `Find(id)` 才会自动加。

**「后台任务一条数据都读不到」**
租户过滤器在没有上下文时不加条件，软删除过滤器照加。任务线程没有 `IVivContext` 时，
被软删的行仍然看不见；想看已删数据要 `Disable<SoftDeletedFilter>()`。

**「事务里的 Dapper 被 SQL Server 拒绝」**
命令没带 `AmbientTransaction`。连接上已经有事务时，这条是硬要求。

**「改了实体，库没跟着变」**
同步不在启动路径上，而且默认不改已有列、不建索引。要结构变化就显式跑 `SyncTableAsync`，索引另写 DDL。

**「批量更新后审计字段是空的」**
达到 200 条就改走 Dapper。那条路不把库里的原行载入内存，盖章要在入参上自己准备好。

**「方言子模块找不到」**
`Viv.Momo.SqlServer` / `Viv.Momo.PostgreSQL` 的 DLL 必须在输出目录（`Viv.Engine` 引用两者，正常宿主满足）；
异常消息会点名未支持的 `DatabaseSourceType`。

---

## 11. 测试

`src/Test/Viv.Momo.Tests`。`InternalsVisibleTo` 打开了指标名，断言时用 `MeterListener` 按仪表名过滤。
`MeterListener` 是进程级的，并行测试类会串台，断言时带上能区分本次调用的标签。
