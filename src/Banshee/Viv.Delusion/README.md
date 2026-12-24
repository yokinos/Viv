# Viv.Delusion

通用工具库。类型扫描、容错映射、雪花 ID、加密/哈希、字符串与日期工具、扩展方法、结果模型与若干基础设施小工具。
不依赖任何 Viv 模块；`Viv.Contracts` 与 `Viv.Contracts.Abstractions` 都不引用它（契约层已拆成零引用，工具不反向绑契约）。

**目录**：[定位与边界](#1-定位与边界) · [代码结构](#2-代码结构) · [Magic 工具集](#3-magic-工具集) ·
[映射 Mapper](#4-映射-mapper) · [扩展方法](#5-扩展方法) · [Snowflake ID](#6-snowflake-id) ·
[口令与加解密](#7-口令与加解密) · [结果与泛型模型](#8-结果与泛型模型) · [其他工具](#9-其他工具) ·
[使用约定](#10-使用约定) · [测试](#11-测试)

---

## 1. 定位与边界

**做**：纯静态工具与数据模型 —— 程序集/类型扫描、对象映射、雪花 ID、摘要与非加密哈希、对称加密、口令哈希、
字符串校验与格式化、表达式树扩展、通用结果/分页/树模型、反射缓存、限速器、可重置懒加载。

**不做**：不感知 DI、HTTP、数据库、消息队列；不持有实例状态（除静态缓存）；不包含业务规则。
仅有的两个依赖是 `Newtonsoft.Json`（JSON 扩展与映射）与 `System.IO.Hashing`（非加密哈希）。

> **维护约定**：本项目的公开 API 是通用工具，**判断死代码不能只看本仓引用数**。
> 例如 `EncryptMagic.HashMd5` / `HashSHA256` / AES 系列、`StringMagic` 的各类校验，
> 会被业务代码或仓库外场景使用；不要因为「本仓搜不到调用」就删除。

---

## 2. 代码结构

```
Viv.Delusion/
├── Magic/          IdMagic、TypeScanMagic、EncryptMagic、HashMagic、StringMagic、
│                   DateTimeMagic、BitIndexMaskMagic、EnumMagic、RandomMagic（含 SecureRandomMagic）、DataTableMagic
├── Mapper/         SafeMapper（容错入口）、EmitMapper（动态委托）、ExpressionMapper（表达式树，默认关）
├── Extension/      Extensions（JSON / 转换 / 集合 / 表达式树，按 partial 拆分）
├── Snowflake/      IIdGenerator、DefaultIdGenerator、LeafSnowflakeIdGenerator、
│                   SnowflakeIdGenerator、SnowflakeOptions
├── Security/       PasswordHash（PBKDF2-SHA256）
├── Generic/        PagedList<T>、TreeItem<T>、KeyValueItem<TKey,TValue>
├── VivConfigRegistry.cs       线程安全静态类型缓存（Add/Get/Remove/ClearAll）
├── VivTypeReflectionCache.cs  全局类型属性缓存（不要另建静态类型缓存）
├── ResettableLazy.cs          可重置的 Lazy<T>
├── QpsRateLimiter.cs          按间隔节流的 QPS 限速
├── EmbeddedConfigExtractor.cs 提取嵌入资源到文件
├── FuncResult(.T).cs          通用结果模型（实现 IBooleanResult）
├── IBooleanResult.cs          「成败」契约（`Viv.Engine.Abstractions` 的 FailDetector 认它）
├── DateFormat.cs              日期格式枚举
└── EncrypOptions.cs / EncrypType.cs  对称加密参数与算法枚举
```

---

## 3. Magic 工具集

| 类 | 能力 | 注意点 |
|---|---|---|
| `IdMagic` | `SetDefault(IIdGenerator)` / `NextId()` / `NextIdString()` | 默认生成器由 `Viv.Engine` 按 `EnvOption.MachineId` 设置；漏设会解析失败 |
| `TypeScanMagic` | `ScanTypes<TBase>` / `ScanByInterface` / `ScanByAttribute` / `ScanRange` / `Scan(FilterTypeOptions)` / `ForceLoadReferencedAssemblies` | 业务程序集常是懒加载，**扫描前先 `ForceLoadReferencedAssemblies`**；`FilterTypeOptions` 支持 `AssemblyName` + `Namespace` 前缀 + `BaseType` / `AttributeType`（程序集限定名字符串）+ 类名前缀/后缀 |
| `EncryptMagic` | `HashMd5`、`HashSHA256`、`EncryptDES/DecryptDES`、`Encrypt3DES/Decrypt3DES`、`EncryptAES/DecryptAES`、`DecryptRaw` | 通用加解密/摘要工具（非口令方案；口令走 `PasswordHash`）；选项见 `EncrypOptions`（`CipherMode` 默认 CBC、`PaddingMode` 默认 PKCS7） |
| `HashMagic` | `Compute(HashMode, key)`：`Crc32` / `Crc64` / `XxHash32` / `XxHash64` / `XxHash3` / `XxHash128` / `Crc64Xz` | **非加密哈希**，禁用于口令/签名/防篡改；`Crc64`（高位熵高，不要直接取低模）与 `Crc64Xz`（低位均匀，适合取模分桶）互不兼容；空/`null` 返回 0；字符串按 UTF-16 LE 字节算 |
| `StringMagic` | 正则校验：`IsEmail/IsMobile/IsIDCard/IsIPV4Address/IsNumber/IsDecimal/IsChinese/IsEnglish`；`UrlEncode/UrlDecode`、`JsonFormat`、`FirstLowerCase/FirstUpperCase`、`SplitCamelCase`、`RemoveEnd` | 正则走 `GeneratedRegex`；`Partial` 编译依赖源生成器 |
| `DateTimeMagic` | `GetAge(DateTime?)` → `AgeView` | |
| `BitIndexMaskMagic` | `BigInteger` 位掩码：`Has/Add/Remove/Combine/CreateMask/ToBytes/FromBytes/ToText/FromText` | 位序号从 0 计；文本/字节进出成对使用 |
| `EnumMagic` | `EnumToList(Type)` → `List<KeyValueItem<string,int>>`、`GetDescription(Enum)`、`Parse<T>(object)` | 描述取 `[Description]` |
| `RandomMagic` | 线程安全的随机：`Next*` / `NextBytes` / `NextDouble` / `NextSingle` / `NextInt64` | 非加密场景使用 |
| `SecureRandomMagic` | 密码学安全随机字节：`NextBytes(Span<byte>)` / `NextBytes(int)` | 包装 `RandomNumberGenerator`；**不提供 `Next(max)`**（取模有分布偏差） |
| `DataTableMagic` | `ToList<T>(DataTable)`、`ToDataTable<T>(IList<T>)`、`GetColumnNames` | 按属性名做列映射 |

---

## 4. 映射 Mapper

| 入口 | 行为 | 何时用 |
|---|---|---|
| `SafeMapper.TryConvert<T>(source, defaultValue, culture?)` | 容错转换，**失败返回默认值，绝不抛异常**；支持基础类型、枚举、`DateTime/DateTimeOffset`、Unix 时间戳（秒/毫秒自动判断）、多语言文化、时区、JSON 字符串、自定义对象与集合 | 外部脏数据、配置/表单/协议字段等类型不确定的入口 |
| `EmitMapper.Map<TTarget>(object source)` | 生成并缓存 `源类型 -> 目标类型` 的映射委托（`ReaderWriterLockSlim` 保护缓存） | `SafeMapper` 内部对自定义类型的映射实现 |
| `ExpressionMapper.Map<TTarget>` | 表达式树编译版映射 | `ExpressionMapper.IsEnabled = false` 默认关闭；常规不用 |

字段固定、强类型的映射优先用业务层的 `Riok.Mapperly`（编译期源生成）；`SafeMapper` 面向「不确定 / 脏数据」。

---

## 5. 扩展方法

`Viv.Delusion.Extension.Extensions`（命名空间是单数 `Extension`）是 partial 静态类，按文件拆分：

| 文件 | 能力 |
|---|---|
| `Extensions.cs` | `ToJson` / `DeserializeJson`、`As<T>`（容错转换入口）、`ToDataTable` / `ToList`、`ToUnixTime`、`ExtToString`（对象 / `DateTime` / `DateTimeOffset`）、`ExtToLocalString`、`DeepCopy<T>`、`IsNullOrEmpty`、`Nvl`、`Between`、`GetDescription`、`ToBytes`、`GetAttribute<T>` |
| `Extensions.Convert.cs` | 类型转换相关 |
| `Extensions.Enumerable.cs` | `Join`、`Page`、`GenerateTree`（配合 `TreeItem<T>`）、`LeftJoin` / `InnerJoin`、`IsNullOrEmpty`（集合 / DataTable） |
| `Extensions.ExpressionTree.cs` | `And` / `Or` 组合表达式（`Expression<Func<T,bool>>`） |

---

## 6. Snowflake ID

- `IIdGenerator`（`Snowflake/` 目录，命名空间 `Viv.Delusion.Snowflake`）：**只暴露 `long NextId()`**，不接收机器号 —— 机器号属于部署期身份，由装配方注入，避免调用方伪造节点身份。
- `SnowflakeIdGenerator`：经典 Twitter Snowflake（41 位毫秒 + 10 位机器 + 12 位序列，纪元 2010-11-04），固定位宽，仅构造入参 `machineId`。
- `LeafSnowflakeIdGenerator`：优化版，可配置位宽/纪元/回拨容忍；构造入参 `SnowflakeOptions`。
- `DefaultIdGenerator`：把 `LeafSnowflakeIdGenerator` 适配成 `IIdGenerator` 的薄转发层（无状态，线程安全由内层保证）。`Viv.Engine` 用 `EnvOption.MachineId` 创建它并 `IdMagic.SetDefault`。
- `SnowflakeOptions`：`Twepoch`（默认 `1609459200000`）、`MachineIdBits=10`、`SequenceBits=12`、`MaxClockBackwardMs=5`、`MachineId=1`。时钟回拨超限抛 `InvalidOperationException`，绝不返回可能重复的 ID。
- 雪花 ID 可反解出生成时间，不要当作不可推测的凭据。

---

## 7. 口令与加解密

- **`PasswordHash`（`Security/`）**：PBKDF2-SHA256，每用户独立盐、固定时间比较。
  - 存储格式：`Hash = "pbkdf2-sha256${迭代次数}${base64(key)}"`，`Salt = base64(随机盐)`；
  - `Hash(password)` → `(Hash, Salt)`；`Verify(hash, salt, password, out needsRehash)` —— 迭代次数调高后可凭 `needsRehash` 触发升级；
  - 默认迭代 `100_000`（`DefaultIterations`），验证时上限为 20 倍（防恶意超大迭代号打满 CPU）；盐 16 字节、key 32 字节（验证支持 16~64）；
  - **只认这一种格式**，不带 `pbkdf2-sha256$` 前缀的历史 MD5 串一律验证失败。
- **`EncryptMagic` + `EncrypOptions` / `EncrypType`**：对称加解密（DES / TripleDES / AES）与摘要（MD5 / SHA256）。`EncrypType` 选算法，`EncrypOptions` 控制 `Mode`（默认 CBC）与 `PaddingMode`（默认 PKCS7）；`DecryptRaw` 供自定义 IV/密钥的调用方直接使用。`EncryptMagic` 是通用工具，不是口令方案。

---

## 8. 结果与泛型模型

| 类型 | 说明 |
|---|---|
| `IBooleanResult` | 只有 `bool IsSuccess`；`Viv.Engine.Abstractions` 的 `FailDetector` 据此判断业务成败（直接返回 `FuncResult` 的服务方法也算数） |
| `FuncResult` / `FuncResult<T>` | `IsSuccess` / `Message` / `Data`；静态工厂 `Success(...)` / `Failed(...)`；泛型版提供强类型 `Data` |
| `PagedList<T>` | `PageIndex`（默认 1）、`PageSize`（默认 20）、`TotalPages`、`TotalCount`（long）、`IsHaveFrontPage` / `IsHaveNextPage`、`Items` |
| `TreeItem<T>` | `Node` + `Children` 无限层级；配合 `Extensions.GenerateTree` 由扁平集合建树 |
| `KeyValueItem<TKey,TValue>` | 可读写、可空、可继承的键值模型（DTO / 配置绑定用）；**可变，不要作为 `Dictionary` / `HashSet` 的键** |

---

## 9. 其他工具

| 类型 | 说明 |
|---|---|
| `VivTypeReflectionCache` | 全局类型属性缓存（`GetPropertieList<T>()` / `(Type)`）；约定**不要在其他地方再静态缓存类型反射结果** |
| `VivConfigRegistry` | 线程安全静态类型缓存：`Add<T>` / `Get<T>` / `Remove<T>` / `ClearAll` |
| `ResettableLazy<T>` | 可重置懒加载：`Value` / `IsValueCreated` / `Reset(forceCreate)`；默认 `ExecutionAndPublication`，重置即换新 `Lazy` |
| `QpsRateLimiter` | 按 `1/qps` 间隔节流（`WaitAsync`，`Stopwatch` 计时 + 信号量）；构造时 `qps <= 0` 抛 |
| `EmbeddedConfigExtractor` | `ExtractConfig(assemblyName, resourceName, outputPath)` 把嵌入资源写到磁盘 |
| `DateFormat` | 日期格式枚举：`ShortDate`（`yyyyMMdd`）、`Date`、`LongDate`、`CompactLongDate`、`Time`、`StandardTime` 等 |

---

## 10. 使用约定

- **摘要与哈希别混用**：口令只走 `PasswordHash`；`HashMagic` 仅非加密用途；`EncryptMagic.HashMd5/HashSHA256` 是通用摘要，不要当口令方案但也不要因无引用删除。
- **扫描前先强制加载程序集**：`TypeScanMagic.ScanTypes` 只扫已加载程序集，懒加载的业务 Core 要先 `ForceLoadReferencedAssemblies()`（Engine / Momo / Nana / LocalEventRegistration 都这么做）。
- **`SafeMapper` 不抛异常**：业务需要「转换失败就必须失败」时不要用它，改用显式解析。
- **`KeyValueItem` 可变**：适合 DTO / 配置绑定，不适合做字典键；需要不可变语义用 `KeyValuePair` 或 record。
- **`ExpressionMapper` 默认禁用**：`IsEnabled = false`，不要随手启用；对象映射请优先 Mapperly 或 `SafeMapper`。
- **`SecureRandomMagic` 没有 `Next(max)`**：取模有偏差；需要均匀整数用拒绝采样。
- **Delusion 不引任何 Viv 工程**：新增工具仍然只放纯静态逻辑/模型；需要 DI、HTTP、数据库、MQ 语义的工具放到对应模块，不要把 `Viv.Delusion` 当第二仓库。

---

## 11. 测试

`src/Test/Viv.Delusion.Tests`：`Crc64Tests`、`EncryptMagicTests`、`EnumMagicTests`、`ExtensionsTests`、`PasswordHashTests`、`SnowflakeIdTests`、`StringMagicTests`、`AsTests` 等。
