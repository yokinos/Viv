# Viv.Redis

缓存和分布式锁的底层实现。面向 RESP 兼容服务端（Redis / Valkey / Garnet），客户端是 StackExchange.Redis；
按键把命令送到对应的库，失败抛 `VivConnectionException`，不吞成默认值。

业务注入 `IRedisService`（单接口全能力；接口签名不含 StackExchange.Redis 类型）。
`IDistributedLock` 接口在 `Viv.Contracts.Abstractions`，`[VivDistributedLock]` 特性在 `Viv.Contracts.Attributes`，
带重试的锁门面与拦截器在 `Viv.Engine`（`Locking/`），本工程提供底层加解锁脚本、重入判定与自动续期。

**目录**：[定位与边界](#1-定位与边界) · [代码结构](#2-代码结构) · [连接与分库](#3-连接与分库) ·
[键值](#4-键值) · [分布式锁](#5-分布式锁) · [配置](#6-配置) · [接入](#7-接入) ·
[可观测性](#8-可观测性) · [常见坑](#9-常见坑) · [测试](#10-测试)

---

## 1. 定位与边界

**做**：字符串、Hash、List、发布订阅、Lua、按键分库、可重入锁、锁自动续期、连接预热、`PING` 健康检查。

**不做**：

| 不做的事 | 原因 |
|---|---|
| 不在集群里使用多个 DB | 集群只有 DB 0。`MaxDbIndex` 在集群下必须是 0 |
| 不替调用方检查多键是否同库 | `ExecuteScriptAsync` 只接受一个 key。多键脚本要调用方自己保证落在同一个 DB |
| 不做缓存击穿保护 | 那是 `DataAccessCacheBase`（Viv.Momo）的事。这里只提供读写和锁 |
| 不把空键当成错误 | 空键直接返回默认值，不打到 Redis |
| 不把连接失败伪装成未命中 | 命令失败抛 `VivConnectionException`。键不存在才返回 `null` / 默认值 |

一句话：**Redis 管「这个键在哪个库、这把锁是谁的」，不管「未命中之后该不该查数据库」。**

`CacheOption.IsEnabled = false`，或 `CacheProviderType` 不是 `Redis` / `Garnet` 时，`IRedisService` 和 `IDistributedLock` 都不会注册。标了 `[VivDistributedLock]` 的类型也不会套代理。

---

## 2. 代码结构

`Viv.Redis` 只依赖 `Viv.Contracts`、`Viv.Aoi`、`Viv.Log` 与 `StackExchange.Redis`（21 个文件）：

```
Viv.Redis/
├── IRedisService.cs        业务唯一入口契约（55 成员：KV / Hash / List / 发布订阅 / 锁 / 脚本 / PING）
├── ScriptResult.cs         Lua 返回值（`IsNull` / `AsLong` / `AsString` / `AsStringArray`），屏蔽 RedisResult
├── RedisConnectionProvider.cs  单机 / 集群 / 哨兵连接，DI 单例、进程内一条连接
├── RedisKeyRouter.cs       键 → DB 下标（集群强制 0 / DefaultDatabase 回落）
├── VivRedis.cs             四个 ExecuteRedis* 收口：Span、指标、异常包装（protected，只给实现继承）
├── RedisService*.cs        IRedisService 实现（main + Cache / Hash / List / PubSub / Lock partial）
├── RedisLockScripts.cs     加锁 / 释放 / 续期共用的 Lua
├── LockAutoRenewal.cs      按锁键登记续期循环
├── RedisMetrics.cs         Meter Viv.Redis
├── RedisMode.cs / RedisOptions.cs / DbSelectorType.cs
└── DbAllocator/            IDbAllocator + None / KeyHash / TenantIdHash 三个实现
```

| 类型 | 职责 | 生命周期 |
|---|---|---|
| `IRedisService` | 业务唯一入口，实现是 `RedisService` | 单例 |
| `VivRedis` | 按 key 取 `IDatabase` 再执行。span 包在这四个重载上，不逐个方法挂 | 单例（基类） |
| `RedisConnectionProvider` | `ConnectionMultiplexer` 懒加载，三种部署模式；`GetConnectionAsync` 为 internal | DI 单例 |
| `RedisKeyRouter` | `IDbAllocator` 算库 + 取 `IDatabase`；集群强制 0 | internal，随 `VivRedis` 创建 |
| `IDbAllocator` | 键到 DB 下标。批量调用先分组，每组一条命令 | 单例 |
| `LockAutoRenewal` | 到期时间过半时续一次。续期失败就停，避免空转 | 进程内静态表 |

`Record*` 是 public：分布式锁的埋点在 `Viv.Engine`、缓存回源的埋点在 `Viv.Momo`，`internal` 够不着。Meter 和仪表本身仍是 internal。

---

## 3. 连接与分库

```
IRedisService
  └─ VivRedis.ExecuteRedis*
       ├─ 空键 → default，不连 Redis
       ├─ RedisKeyRouter：IDbAllocator 算出 DB + RedisConnectionProvider 的 ConnectionMultiplexer
       └─ ConnectionMultiplexer.GetDatabase(db)
```

`RedisMode`：

| 模式 | 连接从哪来 |
|---|---|
| `Standalone` | `ConnectionString`，例如 `127.0.0.1:6379,password=…` |
| `Cluster` | 同一条连接串写多个节点。只用 DB 0 |
| `Sentinel` | `SentinelEndPoints` + `SentinelMasterName`。密码走 `Password`，不写进连接串 |

连接在第一次解析 `IRedisService` 时建立。`RedisPreheatHostedService`（在 `Viv.Engine/HostedServices`）在启动时解析一次，
免得开机后还没人碰缓存，`/health` 的 redis 项报「配置未初始化」。

分库由 `DbSelectorType`（`RedisOptions.SelectorType`）决定。**上线之后不要改 `MaxDbIndex`**：改了，同一把键会落到别的库，看起来像缓存全部失效。

| `SelectorType` | 落点 |
|---|---|
| `None`（默认） | 全部进 `DefaultDatabase` |
| `KeyHash` | `XxHash64(key) % (MaxDbIndex + 1)`。不用 CRC，低位取模会把 16 个库打成 8 个 |
| `TenantIdHash` | `IVivContext.SubjectId % (MaxDbIndex + 1)`。同一租户的键进同一个库，批量不必再拆 |

`MaxDbIndex` 默认 12，建议不超过 13，留两个库给运维。集群模式强制 0。
生产更稳妥的做法是用键前缀隔离，而不是多 DB。

批量删除、`GetManyAsync` 先按 DB 分组，每组一条命令。返回顺序与入参键的顺序一致。

---

## 4. 键值

值经 `ToJson()` 写入：`string` 存原文，其他类型存 JSON。读回来用 `SafeMapper`，
不要对 `RedisValue` 再 `SerializeObject` 一次，那会得到一截转义垃圾。

| 能力 | 方法 | 缺键时 |
|---|---|---|
| 字符串 | `Add` / `Get<T>` / `Remove` / `Exist` / `Increment` | `Get` 返回默认值。`Add` 默认 600 秒 |
| 批量读 | `GetManyAsync` | 对应位置是 `null`，不反序列化 |
| Hash | `HashSet` / `HashGet<T>` / `HashGetAll` | 字段不存在返回默认值，整键不存在返回空字典 |
| List | `ListPush`（右侧入）/ `ListPop`（右侧出）/ `ListRange` | 空列表返回 `null` 或空列表 |
| 发布订阅 | `Publish(string channel, ...)` / `Subscribe<T>(string channel, ...)` | 发布返回收到消息的客户端数；频道名是普通字符串（内部 `RedisChannel.Literal`） |
| Lua | `ExecuteScriptAsync(script, key, args)` → `ScriptResult` | 只允许一个 key。参数按字符串传入，脚本里用 `tonumber`；结果用 `IsNull` / `AsLong` / `AsString` / `AsStringArray` |

`Increment` 在键不存在时从 0 起算。`DelayExpire` 在键不存在或本来就没有过期时间时返回 `false`。
`PingAsync` 在连接/命令故障时抛 `VivConnectionException`（健康检查与预热用它）。

`Exist` 在 Redis 不可用时抛连接异常，不会返回 `false`。把连不上当成「没有这个键」，调用方会去建一个其实已经存在的资源。

---

## 5. 分布式锁

锁值只有两种编码，归属判断在 C# 和 Lua 里是同一条规则：

| | 值 | 判定 |
|---|---|---|
| 非重入 | `holderId` 原文 | 全等 |
| 重入 | `holderId` + 换行 + 次数 | 先全等，再按 `^(.*)\n%d+$` 取前缀 |

用换行而不是下划线，是为了不把 `order-123_1` 剥成持有者 `order-123`。那样续期会失败，或者把别人的锁认成自己的。

```csharp
var ok = await _redis.AcquireLockAsync(lockKey, TimeSpan.FromSeconds(30), holderId, isReentrant: true);
try
{
    // …
}
finally
{
    await _redis.ReleaseLockAsync(lockKey, holderId, isReentrant: true);
}
```

| 行为 | 说明 |
|---|---|
| 加锁 | 不存在就写入并设置过期。重入时次数加一，过期时间按本次 `expire` 重设 |
| 释放 | 次数大于 1 时减一，并用 `KEEPTTL` 留下剩余时间。次数到 1 就 `DEL`。不是自己的锁返回 `false` |
| 续期 | 拿到锁之后按过期时间的一半循环 `EXPIRE`。`tryRenew` 返回 `false` 或抛异常就停 |
| 强制释放 | `ForceReleaseLock`。不看持有者，只给应急用 |
| 是否被占用 | `IsLockHeldAsync`。`true` 是真有人拿着；`false` 是没人拿着，刚才的失败是瞬时故障。连不上抛 `DistributedLockException`，不猜 |

重入递减曾经把 TTL 重写成固定 60 秒，嵌套一退锁就提前失效。现在用 `KEEPTTL`，需要 Redis 6.0+。

续期循环按锁键登记。同一个持有者再次进入复用已有循环；锁已换主则取消旧循环。
续期停了记 `viv.redis.lock.renewal.stopped`：这把锁不会再被续，业务跑到一半就会掉锁。
释放失败记 `viv.redis.lock.release.failed`：锁要等到自然过期，这段时间别的实例进不来。

带重试、和业务方法绑在一起的用法走 `Viv.Engine` 的 `IDistributedLock` / `[VivDistributedLock]`（`DistributedLockAccessor` 负责重试与异常包装），不要在业务里自己写循环。

---

## 6. 配置

`VivOptions:CacheOption`（`VivCacheOptions`，`Viv.Engine.Options`；嵌套 `RedisOptions` 在 `Viv.Redis`）。
缓存只在 `IsEnabled` 且 `CacheProviderType` 为 `Redis` 或 `Garnet` 时装上（两者共用同一套实现与连接栈，响应同一条 RESP 契约）。

> **接 Garnet 的硬前提**：Garnet 的 Lua 默认关闭，部署必须 `--lua`（否则分布式锁全挂）；没有 Sentinel 模式（`RedisMode` 只能 `Standalone` / `Cluster`，Cluster 控制面无自动故障转移）；多 DB 需 `--max-databases ≥ MaxDbIndex + 1`。会话/持久化默认仅内存，需要重启保留就开 `--aof` 或 `--checkpoint-freq` + 卷。

| 配置项 | 默认 | 说明 |
|---|---|---|
| `RedisMode` | `Standalone` | `Cluster = 1`，`Sentinel = 2` |
| `ConnectionString` | 空 | 单机和集群用。哨兵不用它 |
| `SentinelEndPoints` | `[]` | `ip:port` |
| `SentinelMasterName` | 空 | 哨兵必填，例如 `mymaster` |
| `Password` | 空 | 哨兵模式的统一密码 |
| `ConnectTimeout` / `SyncTimeout` | 5000 毫秒 | |
| `AbortOnConnectFail` | `false` | 连接失败时重试，而不是立刻放弃 |
| `AllowAdmin` | `false` | 集群和哨兵建议打开 |
| `DefaultDatabase` | 0 | `SelectorType = None` 时全部进这里 |
| `KeepAlive` | 60 秒 | |
| `MaxDbIndex` | 12 | 可用范围 `0 … MaxDbIndex`。上线后不要改 |
| `SelectorType` | `None` | `KeyHash = 1`，`TenantIdHash = 2`（`DbSelectorType`） |

凭据不入库。本地放 `appsettings.Development.json`，生产用 `VivOptions__CacheOption__RedisOptions__ConnectionString`。

---

## 7. 接入

`AddViv` 注册 `IRedisService`、`IDistributedLock`（Engine 的 `DistributedLockAccessor`）和预热宿主，业务不用再注册。

```csharp
public class StockCache
{
    private readonly IRedisService _redis;
    public StockCache(IRedisService redis) => _redis = redis;

    public Task<bool> PutAsync(long skuId, int qty)
        => _redis.AddAsync($"stock:{skuId}", qty, TimeSpan.FromMinutes(10));
}
```

`/health` 的 `redis` 项打在 **ready** 上，不打 live。探的是一次真的 `PING`（经 `IRedisService.PingAsync`，不再直接访问静态连接）：
连接对象在断开之后照样拿得到，拿它当判据会永远绿。Redis 挂了不该让编排系统重启进程。

`DataAccessCacheBase` 在 Redis 不可用时回源数据库，并记 `viv.redis.fallback`。
那是「缓存单点不能变成接口 502」和「主库压力翻倍」之间的取舍，速率看这个指标，不看一条一条的错误日志。

---

## 8. 可观测性

指标 Meter 名 **`Viv.Redis`**（`RedisMetrics`）。命令 span 名固定 `redis.command`，操作名走 `op` 标签（`RedisService` 的方法名）。

| 指标 | 标签 | 读法 |
|---|---|---|
| `viv.redis.command.duration` | `result` | 一次命令的耗时，成败都记 |
| `viv.redis.errors` | | 命令失败次数。和 duration 的 `result=error` 是同一次 |
| `viv.redis.connection.failed` / `.restored` | `endpoint` | 连接事件，不是某次调用失败。两个一起看才是抖了多久 |
| `viv.redis.cache.result` | `result` | `hit` / `miss`，用来算命中率 |
| `viv.redis.fallback` | `reason` | `cache` 或 `lock`。Redis 挂了、库压力翻倍的信号 |
| `viv.redis.lock.acquire.duration` | `result` | 含重试等待。`timeout` 是重试耗尽仍没拿到 |
| `viv.redis.lock.renewal.stopped` | | 续期停了，锁会在到期时掉 |
| `viv.redis.lock.release.failed` | | 没放开。别人要等到自然过期 |

---

## 9. 常见坑

**「改了分库配置，缓存像是被清空了」**
`MaxDbIndex` 或 `SelectorType` 一变，旧键还在原来的库里，新计算落到另一库。当成失效处理，不要在生产上改这个值。

**「集群里部分键永远读不到」**
集群不支持多 DB。`MaxDbIndex` 不是 0 时，分库结果会被夹到 0，或者根本不该启用 `KeyHash`。集群只用 DB 0，用键前缀隔离。

**「取锁失败，分不清是别人拿着还是 Redis 抖了」**
看 `IsLockHeldAsync`，不要把 `AcquireLock` 的 `false` 当成竞争。连不上时它抛 `DistributedLockException`，这时候重试和「等别人放开」是两条路。

**「重入退了一层，锁提前没了」**
释放必须和加锁使用同一个 `isReentrant`。重入释放依赖 `KEEPTTL`，Redis 要 6.0 及以上。

**「发布出去了，订阅端反序列化是空的」**
写入用 `ToJson()`。订阅端的 `T` 要和发布时的形状一致。`string` 存的是原文，不要再包一层 JSON。

**「健康检查刚启动就红，Redis 其实是好的」**
没有预热时，第一次 `PING` 发生在配置初始化之前。`RedisPreheatHostedService` 负责把这件事提前做掉。

---

## 10. 测试

`src/Test/Viv.Redis.Tests`。锁的归属规则有不连 Redis 的单测（`RedisLockScripts.OwnedBy` 与 Lua 同一条规则）。
分库、配置和指标各自有测试。`InternalsVisibleTo` 打开了仪表，断言时按 `MeterListener` 读。
它是进程级的，并行测试要按标签把别的类的样本滤掉。
