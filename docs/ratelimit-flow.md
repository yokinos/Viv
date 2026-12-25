# 限流链路（网关分布式限流）

网关层的**多规则、多维度、可热更新**限流组件：规则既可以写在网关的 `viv.ratelimit.json`，也可以由各子服务在控制器上贴 `[VivRateLimit]` 自动上报；网关把两个来源合并后，在认证前后两段执行固定窗口计数，计数落在 Redis 里，多网关副本共用一份配额。

涉及代码集中在 `src/Banshee/Viv.Engine.Hosting/RateLimit/`（特性与清单构建）、`Viv.Engine.Http/RateLimit/` 与 `Viv.Engine.Http/Options/VivRateLimitOptions.cs`（限流模型）、`Viv.Engine.Gateway/RateLimit/`、`Viv.Engine.Gateway/VivStartGatewayExtensions.cs`、`Viv.Engine.Hosting/VivStartApiExtensions.cs`。

## 1. 总览

```mermaid
flowchart LR
    subgraph API["子服务（Apex / Herta / ...）"]
        A1["控制器 [VivRateLimit] 特性"]
        A2["启动扫描 + 校验<br/>VivRateLimitManifestBuilder"]
        A3["GET /_viv/ratelimits<br/>（RunVivApi 自动映射）"]
        A1 --> A2 --> A3
    end

    subgraph GW["网关 Viv.Aspire.Gateway"]
        G1["RateLimitRuleDiscoveryService<br/>定时拉取各服务清单"]
        G2["本地 viv.ratelimit.json<br/>DefaultRule / Rules / Whitelist"]
        G3["RateLimitRuleSetProvider<br/>合并编译 + 热重载"]
        G4["中间件·认证前<br/>ip / global 规则"]
        G5["中间件·认证后<br/>user / appId / tenant / custom 规则<br/>+ 白名单 + IVivRateLimitGate"]
        G6["YARP 转发下游"]
        G1 --> G3
        G2 --> G3
        G3 --> G4
        G4 --> G5
        G5 --> G6
    end

    A3 -->|"每 30s 轮询<br/>（ClusterId=cluster-{短名}）"| G1
    R[("Redis<br/>viv:rl:* 计数键")] <--> G4
    R <--> G5
```

请求路径（`RunVivGateway` 管道顺序）：

```
UseForwardedHeaders → RequestTrackMiddleware → ApiStartedMiddleware → UseWebSockets → UseCors
  → DistributedRateLimitMiddleware(PreAuth)     // 只跑 ip / global 规则
  → UseAuthentication → UseAuthorization
  → DistributedRateLimitMiddleware(PostAuth)    // user / appId / tenant / custom + 白名单 + 自建判定
  → UseOutputCache → 剥离伪造头 / 回填并签名 x-viv-* → MapReverseProxy
```

## 2. 规则从哪来

规则有两个来源，编译时**合并**：本地 `viv.ratelimit.json` 的 `DefaultRule` + `Rules[]`，加上从各子服务拉到的清单。

### 2.1 网关本地：`viv.ratelimit.json`

配置在 `Viv.Aspire.Gateway/viv.ratelimit.json`（`AddVivGateway` 里 `AddJsonFile(..., optional: false, reloadOnChange: true)` 加载），绑定到 `VivRateLimitOptions`，节名 `CustomRateLimit`，文件改动下一次编译快照即生效（热重载）。

```jsonc
{
  "CustomRateLimit": {
    // 默认规则：没有匹配条件，对所有请求生效（节点缺席时按 100 次 / 10 秒 / 本机排队 2 处理）
    "DefaultRule": {
      "Dimension": "ip",
      "PermitLimit": 100,
      "Window": 10,
      "QueueLimit": 2
    },
    "Rules": [
      {
        "Name": "login-ip",          // 规则名，服务内/全局唯一，进计数键
        "Service": "apex",           // 可选：服务短名；空 = 所有服务
        "Path": "/api/account/apexLogin", // 可选：下游视角路径模式
        "Methods": ["POST"],         // 可选：限定 HTTP 方法
        "Dimension": "ip",           // 维度：ip/user/appId/tenant/global/custom
        "PermitLimit": 10,
        "Window": 60,
        "QueueLimit": 0
      }
    ],
    "Whitelist": {
      "Ip": ["127.0.0.1", "::1", "10.0.0.0/8"],
      "AppId": ["1001"],
      "UserId": ["u-123"],
      "Tenant": ["501"]
    }
  }
}
```

| 字段 | 说明 |
|---|---|
| `Name` | 必填，规则唯一标识；小写字母/数字/`-`/`_`/`.`，最长 100。进计数键，**改阈值不换键，改规则名 = 开新配额** |
| `Service` | 服务短名（`apex`/`herta`/...），只匹配 `/{短名}/api/**` 路由；空 = 所有服务 |
| `Path` | 下游视角的路径模式（写 `/{短名}` 后面的部分，如 `/api/chat/send`）；空 = 不限路径。支持 `*` / `{param}` 匹配单段、`**` 匹配 0..N 段，大小写不敏感，尾斜杠无关；**模式只参与匹配，不参与计数键**（否则 `/api/user/123` 和 `/api/user/456` 各算一份配额） |
| `Methods` | 限定 HTTP 方法（大小写不敏感）；空 = 不限 |
| `Dimension` | 计数维度，见 §4。默认 `ip` |
| `CustomDimension` | 仅 `Dimension = custom` 时必填，对应网关注册的 `IVivRateLimitDimensionProvider.Name`（如 `device`） |
| `PermitLimit` | 窗口内允许的请求数；`<= 0` 表示该规则**不限流**（对默认规则即全局关闭限流） |
| `Window` | 窗口长度（秒），0/负数按 1 秒 |
| `QueueLimit` | 超出配额后的本机排队长度；**只在 Redis 不可用、走本机降级路径时生效**，分布式路径不排队、直接 429 |

### 2.2 子服务声明：`[VivRateLimit]` 特性

控制器或 Action 上贴特性，API 启动时框架自动扫描生成清单，**不用手写接口**。

```csharp
// 显式规则名
[VivRateLimit("chat-send-user", Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
[HttpPost("send")]
public Task<...> Send(...)

// 省略规则名：自动 {controller}-{action}-{序号}，这里得到 chat-send-1（第 2 个自动命名特性是 -2）
[VivRateLimit(Dimension = VivRateLimitDimension.Ip, PermitLimit = 30, Window = 60)]
[VivRateLimit(Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
[HttpPost("send")]
```

| 属性 | 说明 |
|---|---|
| `Name` | 可省略。不填自动生成 `{controller}-{action}-{序号}`（`ControllerName` 去掉 `Controller` 后缀、动作名、全小写；同一动作上自动命名特性按声明顺序从 1 递增，显式 `Name` 不占序号）。控制器上的特性对每个 Action 各生成一条：显式 `Name` 时是 `{Name}-{action}`，省略时同样是 `{controller}-{action}-{序号}` |
| `Dimension` / `CustomDimension` / `PermitLimit` / `Window` / `QueueLimit` | 含义同 JSON；`Dimension = Custom` 必须配 `CustomDimension`，非 Custom 配了会报错 |
| `Methods` | 不填时自动取动作自身的 HTTP 方法（`[HttpPost]` → `POST`） |

清单里的 `Path` 自动取端点路由模板（如 `/api/Chat/send`；`{id:int}` 保留、`{*rest}` catch-all 转 `**`）。

**启动期校验**（`VivRateLimitManifestBuilder`，违反直接抛异常、服务起不来）：

- 特性只能标在 `/api` 路由的接口上（网关只匹配 `/{短名}/api/**`，标在 `/internal/**` 等位置永远不生效）；
- `Window > 0`、`QueueLimit >= 0`、`Dimension` 合法、`Methods` 不含空白项；
- `Custom` 必填 `CustomDimension`（`[a-z0-9_-]`，≤64），非 Custom 不许填；
- 规则名合法（小写字母/数字/`-`/`_`，≤64）且服务内唯一。动作重载、同一动作多路由会造成自动命名重名，此时请显式指定 `Name`。

**自动映射的清单端点**：`RunVivApi` 在 `MapControllers()` 之后自动执行：

```csharp
var manifest = VivRateLimitManifestBuilder.Build(((IEndpointRouteBuilder)app).DataSources, DateTimeOffset.UtcNow);
app.MapGet(VivRateLimitManifest.EndpointPath,   // "/_viv/ratelimits"
        () => Results.Json(manifest, VivRateLimitManifestJson.Options))
   .AllowAnonymous();
```

- 路径 `/_viv/ratelimits` 不在网关路由模板（`/{短名}/api/**`、`/docs/**`、`/ws/**`）里，**外网透不出去**，只供网关直连服务拉取；不走 MVC 信封，直接输出 JSON；端点标了 `ExcludeFromDescription()`，不会出现在 OpenAPI / Scalar 对外文档中。
- 清单在**服务启动时生成一次**（`GeneratedAtUnixMs` = 启动时刻），改特性需要重启服务才更新。
- 响应示例（camelCase，枚举按字符串）：

```json
{
  "generatedAtUnixMs": 1766389200000,
  "rules": [
    {
      "name": "chat-send-1",
      "service": null,
      "path": "/api/Chat/send",
      "methods": ["POST"],
      "dimension": "user",
      "customDimension": null,
      "permitLimit": 5,
      "window": 60,
      "queueLimit": 0
    }
  ]
}
```

排查时可直接访问服务自身端口 `http://localhost:{服务端口}/_viv/ratelimits` 验证清单。

### 2.3 网关拉取：`RateLimitRuleDiscoveryService`

`AddVivGateway` 注册为 HostedService（`AddHttpClient()` + `IProxyConfigProvider`），不需要额外配置服务清单：

- **目标与短名**：直接取 YARP 集群配置 —— `ClusterId = cluster-{短名}`，对集群内**每个 destination** 请求 `GET {address}/_viv/ratelimits`。短名以网关的为准（`VivGateway:ShortNames`/推断），**子服务清单里不带短名**。
- **轮询**：`VivGateway:RateLimitDiscoveryIntervalSeconds`，默认 30 秒；单次请求超时 3 秒。
- **盖章**：拉到的规则在网关侧命名空间化为 `Name = {短名}-{清单规则名}`（如 `herta-chat-send-1`），并设 `Service = 短名`；`Path`/`Methods`/`Dimension`/`CustomDimension`/阈值原样保留。
- **多副本（滚动发布）**：所有副本都拉，取 `GeneratedAtUnixMs` 最大的那份清单（同刻取规则数多者），不合并两个版本的规则。
- **拉取失败**：沿用上次拉到的快照；只在状态切换时打一次告警（首次失败提示「该服务目前只受默认规则限制」）。连续失败超过 `VivGateway:RateLimitDiscoveryStaleSeconds`（默认 300 秒，最小生效值 10 秒）后**丢弃该服务规则**，避免特性已删但旧规则一直生效。恢复正常后打一条「拉取已恢复」。
- **服务从路由里消失**（集群没了）：规则一并移除。
- 规则只存在网关内存，**请求热路径不读清单**。

### 2.4 合并与覆盖

`RateLimitRuleSetProvider` 是网关单例，把 `VivRateLimitOptions`（JSON 绑定快照）+ 发现规则列表 + 已注册的自定义维度集合编译成不可变的 `RateLimitRuleSet`：

- 本地 `Rules[]` 先入表；与发现规则**同名时本地优先**（发现规则被跳过，不报错）——线上可用本地规则覆盖阈值，或把 `PermitLimit` 写成 0 禁用某条上报规则，例如 `"Name": "herta-chat-send-1"`；
- 规则/白名单的非法项不会让整份配置失效：编译期剔除并记入 `Errors`，每次新快照编译时按条打 Warning（`限流配置有问题：...`）；
- 配置热重载后 `IOptionsMonitor.CurrentValue` 换实例，下一次请求即重新编译；
- JSON 写坏导致**绑定失败**（如 `Dimension` 拼成 `"usr"`）时不会把请求变成 500：沿用上一次成功编译的规则集；从未成功过则退回内置默认规则（`ip`，100 次 / 10 秒 / 排队 2），并按错误信息去重告警一次。

## 3. 路径与匹配口径

`RateLimitTargetResolver` 把请求归类：

| 网关请求路径 | Service | 匹配用 Path |
|---|---|---|
| `/{短名}/api/**` | 第一段短名（小写） | 去掉第一段后的下游视角路径，如 `/api/chat/send` |
| `/docs/**`、`/ws/**`、其它 | `null` | 保留网关原路径 |

因此：

- 接口规则（带 `Service` 或 `Path = /api/...`）只作用于 `/{短名}/api/**`；`/docs/**` 与 `/ws/**` **不参与接口规则匹配**，只受 `DefaultRule`（或明确写网关路径的规则）约束；
- 同一请求按 `Service` / `Path` / `Methods` 匹配所有 applicable 规则；**默认规则与具名规则、多条具名规则之间是叠加的**，不会用「更具体的规则」替换默认规则；
- 每个阶段只跑自己维度的规则（见 §4）。

## 4. 维度与两段执行

| 维度 | 取值来源 | 阶段 | 匿名请求 |
|---|---|---|---|
| `ip` | `UseForwardedHeaders` 之后的 `Connection.RemoteIpAddress`（空则 `unknown`） | 认证前 | 正常计数 |
| `global` | 常量 `all`（全网关一个桶） | 认证前 | 正常计数 |
| `user` | JWT `NameIdentifier`（或 `sub`） | 认证后 | 跳过该规则 |
| `appId` | JWT `AppId` | 认证后 | 跳过该规则 |
| `tenant` | JWT `SubjectId` | 认证后 | 跳过该规则 |
| `custom` | 网关注册的 `IVivRateLimitDimensionProvider`（按 `CustomDimension` 匹配） | 认证后 | 由实现决定（返回空则跳过） |

「跳过该规则」= 这条规则本次不计数也不拒绝，不影响其它规则。

为什么分两段：`ip`/`global` 在认证前就能算，刷量请求在 JWT 验签之前就被挡掉；身份类维度只有验签后才能信任 claims。认证前/后是同一个中间件挂两次（`RateLimitStage.PreAuth` / `PostAuth`）。

## 5. 计数、判定与响应

对一个请求在本阶段命中的每条规则：

1. `PermitLimit <= 0` → 跳过；
2. 取维度值，取不到（匿名/缺 claim/自定义取值器返回空）→ 跳过；
3. 命中该维度的**白名单**（§6）→ 跳过，不计数不占配额；
4. 生成计数键：`viv:rl:{规则名}:{维度}:{值}:{窗口片}`，其中 `窗口片 = unixSeconds / Window`；Redis 键 TTL = 窗口 × 2；
5. 所有待计规则**并行**调 `IRateLimitCounter.TryIncrementAsync`：
   - Redis 正常：`RedisRateLimitCounter` 用一段 Lua 脚本原子执行 `INCR`，首次创建时 `PEXPIRE`（避免 INCR 与 EXPIRE 之间崩溃留下永不过期键）；
   - 返回 `null`（未配 Redis / 连接失败 / 超时）：该规则退回**本机降级**，用 `PartitionedRateLimiter<string>` 固定窗口按分区计数，分区键编码 `规则名|维度|值|阈值参数`（改阈值自动换分区）；按状态只打一次降级告警；
6. 判定：`计数 > PermitLimit` 的规则记为超限；**被拒绝的请求也已经记了数**（防刷场景下被拒尝试本来就该占配额）；
7. 任一规则超限 → 返回 `429`，`Retry-After` 取所有超限规则里**最长的窗口**（秒，至少 1）；
8. 全部放行且 `PostAuth` → 依次执行 `IVivRateLimitGate` 自定义判定（§8），全部 Allow 才 `_next` 转发。

并发语义说明：多条规则各计各的 key，没有跨 key 原子性需求，Redis 侧只需单 key Lua；副本扩容后同一规则的配额由 Redis 共享，不会放大。

## 6. 白名单（按维度豁免）

`CustomRateLimit.Whitelist`（随配置快照热重载）：

| 字段 | 匹配方式 |
|---|---|
| `Ip` | 单个 IP 或 CIDR（`10.0.0.0/8`、`::1`），IPv4/IPv6；匹配前把 IPv4-mapped IPv6（`::ffff:10.0.0.1`）还原成 IPv4；主机位不要求全 0 |
| `AppId` / `UserId` / `Tenant` | JWT claims 原始值，精确匹配（Ordinal，去首尾空白） |

- 语义是**按维度豁免**：IP 白名单只跳过 `Dimension = ip` 的规则，用户白名单只跳过 `Dimension = user` 的规则，**不跨维度生效**。原因：身份类白名单要等认证后才知道，不能用来跳过认证前的 IP 防刷；跨维度“一刀切全放行”会破坏两段设计。想让某来源完全不受限，把涉及的维度都加白（或在本地 `Rules` 里把对应规则 `PermitLimit` 设 0）。
- 命中即跳过该规则：不计数、不写 Redis 键、不占本机配额。
- 非法 IP/CIDR、空条目编译期记告警并忽略，**其它合法条目与规则照常生效**；`Global`/`Custom` 维度没有白名单。

## 7. 自定义维度（`Dimension = custom`）

只开放「自定义维度怎么取分区键值」，计数/叠加/降级仍由中间件统一处理：

```csharp
public sealed class DeviceDimensionProvider : IVivRateLimitDimensionProvider
{
    public string Name => "device";

    public string? ResolveDimensionValue(HttpContext context)
        => context.Request.Headers.TryGetValue("X-Device-Id", out var value) ? value.ToString() : null;
}

// 网关宿主（AddVivGateway 之后）
builder.Services.AddSingleton<IVivRateLimitDimensionProvider, DeviceDimensionProvider>();
```

```csharp
[VivRateLimit("chat-device", Dimension = VivRateLimitDimension.Custom, CustomDimension = "device",
              PermitLimit = 10, Window = 60)]
```

- 按 `Name` 匹配规则的 `CustomDimension`（不区分大小写，重名只取第一个）；返回 `null`/空白 = 该规则本次不生效（跳过，不拒绝）；
- 实现抛异常按「取不到值」处理并告警一次（按维度名去重），不会把请求变 500；实现应轻量、无阻塞 IO；
- 规则引用了未注册/非法的 `CustomDimension`、非 Custom 却配了 `CustomDimension`、Custom 没配 `CustomDimension`：编译期报错并忽略该规则（启动期特性也会直接抛）；自定义维度值**原样**进计数键（`:custom:{取值}:`），归一化由实现方负责。

## 8. 自定义放行判定（`IVivRateLimitGate`）

极限场景兜底，框架只提供接口、**没有默认实现**：

```csharp
public interface IVivRateLimitGate
{
    string Name => GetType().Name;   // 仅用于日志
    ValueTask<VivRateLimitVerdict> CheckAsync(HttpContext context, CancellationToken cancellationToken);
}

public readonly record struct VivRateLimitVerdict(bool Allowed, int RetryAfterSeconds = 0)
{
    public static VivRateLimitVerdict Allow => new(true);
    public static VivRateLimitVerdict Deny(int retryAfterSeconds = 1) => new(false, Math.Max(1, retryAfterSeconds));
}
```

```csharp
builder.Services.AddSingleton<IVivRateLimitGate, MyGate>();
```

- 调用时机：`PostAuth` 段、内置规则全部通过之后、转发之前；`PreAuth` 段不调用。被内置规则拒掉的请求不会触发，避免自建昂贵判定承受刷量；
- **只能否决**：`Allow` 继续走后续实现与转发；第一个 `Deny` 立即 429 + `Retry-After` 并短路（后面的实现不再调用）；想绕过内置配额用白名单 / `Custom` 维度，不要指望 gate；
- 每个实现有超时（`VivGateway:RateLimitGateTimeoutMilliseconds`，默认 1000，≤0 用默认值）；**抛异常或超时按放行处理**，按 `Name` 去重只告警一次；客户端断开（`RequestAborted`）正常抛出。

## 9. 网关配置项汇总（`appsettings.json` 的 `VivGateway` 节点）

| 键 | 默认 | 说明 |
|---|---|---|
| `RateLimitDiscoveryIntervalSeconds` | 30 | 轮询子服务清单间隔（秒），≤0 用默认 |
| `RateLimitDiscoveryStaleSeconds` | 300 | 清单连续拉取失败超过此时长丢弃该服务规则（秒），≤0 用默认，最小 10 |
| `RateLimitGateTimeoutMilliseconds` | 1000 | 单个 `IVivRateLimitGate` 判定超时（毫秒），≤0 用默认 |

## 10. 代码地图

| 文件 | 职责 |
|---|---|
| `Options/VivRateLimitOptions.cs` | `VivRateLimitDimension`、`VivRateLimitRule`、`VivRateLimitOptions`、`VivRateLimitWhitelist` |
| `RateLimit/DistributedRateLimitMiddleware.cs` | 两段管道中间件：匹配 → 白名单 → 计数/降级 → 429 → gate → 转发 |
| `RateLimit/IRateLimitCounter.cs` / `RedisRateLimitCounter.cs` | 计数存储抽象与 Redis Lua 实现（异常统一返回 null 交给降级） |
| `RateLimit/RateLimitRuleSet.cs` | 编译规则 + 白名单；路径模式匹配（`**`/`*`/`{param}`）、规则叠加、`IsWhitelisted` |
| `RateLimit/RateLimitRuleSetProvider.cs` | 快照缓存（options 引用 + 发现列表引用）、合并编译、告警、自定义维度查找、绑定失败兜底 |
| `RateLimit/RateLimitRuleDiscoveryService.cs` | 定时拉取各服务 `/_viv/ratelimits`、盖章、多副本选新、失败沿用/过期丢弃 |
| `RateLimit/VivRateLimitAttribute.cs` | 子服务声明特性 |
| `RateLimit/VivRateLimitManifest.cs` | 清单模型、JSON 选项、`VivRateLimitManifestBuilder`（扫描 + 启动校验） |
| `RateLimit/RateLimitWhitelist.cs` | 白名单编译与匹配（含 IP/CIDR） |
| `RateLimit/IVivRateLimitDimensionProvider.cs` | 自定义维度取值扩展 |
| `RateLimit/IVivRateLimitGate.cs` | 自定义放行判定扩展（无默认实现） |
| `VivStartGatewayExtensions.cs` | 配置加载、DI 注册、两段中间件挂载与顺序 |
| `VivStartApiExtensions.cs` | `RunVivApi` 自动映射 `GET /_viv/ratelimits` |

## 11. 常见场景示例

```csharp
// 1) 登录接口按 IP：60 秒 10 次
[VivRateLimit("login-ip", Dimension = VivRateLimitDimension.Ip, PermitLimit = 10, Window = 60)]
[HttpPost("login")]
public Task<...> LoginAsync(...)

// 2) 聊天发送：IP 与单用户双规则叠加
[VivRateLimit("chat-send-ip", Dimension = VivRateLimitDimension.Ip, PermitLimit = 30, Window = 60)]
[VivRateLimit("chat-send-user", Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
[HttpPost("send")]
public Task<...> SendAsync(...)

// 3) 省略规则名：按控制器+动作自动命名（chat-send-1）
[VivRateLimit(Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
[HttpPost("send")]
```

本地覆盖 / 禁用某条上报规则（`viv.ratelimit.json`）：

```jsonc
"Rules": [
  // 覆盖阈值：同名本地规则优先
  { "Name": "herta-chat-send-1", "Service": "herta", "Path": "/api/Chat/send",
    "Dimension": "user", "PermitLimit": 20, "Window": 60 },
  // 禁用：PermitLimit <= 0
  { "Name": "herta-chat-device-1", "Service": "herta", "Path": "/api/Chat/send",
    "Dimension": "custom", "CustomDimension": "device", "PermitLimit": 0, "Window": 60 }
]
```

## 12. 排障与已知限制

**排障**

- 看网关日志：`限流配置有问题：...`（规则/白名单被忽略原因）、`子服务限流规则拉取失败：{短名}（...）` / `加载/更新子服务限流规则：{短名} 共 N 条`、`限流计数器不可用...已退回本机分区限流`、`限流配置绑定失败，已沿用上一次生效的限流规则`、`自定义限流维度 ... 取值失败`、`自定义限流判定 ... 执行失败`。
- 规则是否被网关拉到：看日志里的「加载子服务限流规则」，或直接访问服务 `/_viv/ratelimits` 核对清单。
- Redis 键形如 `viv:rl:default:ip:10.1.2.3:176638920`、`viv:rl:herta-chat-send-1:user:u-100:1766389200`；规则名/维度/窗口片都能反查命中的规则。
- 响应恒为 `429` + `Retry-After`（无响应体），客户端按 `Retry-After` 退避即可。

**已知限制**

- `/_viv/ratelimits` 无鉴权，依赖内网边界（不在网关路由模板里，外网透不出去；服务端口若暴露到不可信网络需自行加防护）。
- 清单在子服务启动时生成一次，改特性需重启该服务；网关侧生效延迟最多一个轮询周期（默认 30s）。
- 同一控制器动作映射多条路由时无法用一个规则表达，自动命名会重名，需要在动作上显式 `Name` 或拆方法。
- 规则/白名单热重载与绑定异常都只影响编译快照；但清单端点本身不热更新（见上一条）。
- 降级路径的 `PartitionedRateLimiter` 按 IP/用户/custom 值动态建分区且没有淘汰 API（框架已知坑），Redis 长时间不可用 + 高基数 user/custom 维度时内存会随活跃键增长。
- 命中 N 条规则产生 N 次 Redis 计数调用（并行发出），所以延迟约为最慢一次，但 Redis 侧命令数随命中规则数线性增长。
