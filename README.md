<div align="center">

<p align="center">
  <img src="assets/vivian.jpg" alt="薇薇安·班希" width="120" height="120" style="border-radius:50%" />
</p>

# Viv

**基于 .NET 10 的微服务基础设施框架** — 数据访问、消息、认证、缓存、长连接、网关、可观测性一次装配。

业务侧只写 **实体 + Service + Repository + Handler**，框架负责扫描注册、租户隔离、统一响应、事务与投递语义。

<p align="center">
  <img src="https://img.shields.io/github/actions/workflow/status/yokinos/Viv/dotnet.yml?style=flat&logo=githubactions&logoColor=white&label=CI" />
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat&logo=dotnet" />
  <img src="https://img.shields.io/badge/C%23-14.0-239120?style=flat&logo=csharp" />
  <img src="https://img.shields.io/badge/PostgreSQL-16-4169E1?style=flat&logo=postgresql" />
  <img src="https://img.shields.io/badge/SQL_Server-2022-CC2927?style=flat&logo=microsoftsqlserver" />
  <img src="https://img.shields.io/badge/Redis-7.x-DC382D?style=flat&logo=redis" />
  <img src="https://img.shields.io/badge/Garnet-2.x-0E7490?style=flat" />
  <img src="https://img.shields.io/badge/RabbitMQ-4.x-FF6600?style=flat&logo=rabbitmq" />
  <img src="https://img.shields.io/badge/Pulsar-188FFF?style=flat&logo=apachepulsar&logoColor=white" />
  <img src="https://img.shields.io/badge/Aspire-13.x-8250DF?style=flat&logo=dotnet" />
</p>

```
   ██╗   ██╗██╗██╗   ██╗
   ██║   ██║██║██║   ██║
   ██║   ██║██║██║   ██║
   ╚██╗ ██╔╝██║╚██╗ ██╔╝
    ╚████╔╝ ██║ ╚████╔╝
     ╚═══╝  ╚═╝  ╚═══╝
```

</div>

## 核心能力

- **多租户隔离** — `Org > Company > Tenant` 分层；`IVivContext`（AsyncLocal）承载身份，EF 全局过滤、Dapper 自动追加租户条件
- **统一认证（SignGate）** — 所有 token 由登录中心统一签发；RS256 非对称密钥，中心持私钥、网关与下游只配公钥验签；会话与刷新令牌轮换存 Redis，支持注销吊销与 JWKS
- **数据访问** — EF Core + Dapper 混合；读写分离、软删除、事务、按实体同步表结构
- **消息** — Wolverine + 可切换 MQ（RabbitMQ / Pulsar）发布订阅（fanout，每个服务一条独立队列/订阅）、消费锁、延迟重投、死信
- **可靠投递** — Outbox 与业务写入同事务；Inbox 按消息级/业务级两族键去重
- **异步任务** — Skirk：长任务持久化、认领执行、进度上报、协作式取消、幂等入队
- **缓存与锁** — Redis / Garnet（RESP 兼容，`CacheProviderType` 可切）多库路由、Cache-Aside、分布式锁（可重入 + 自动续期）
- **长连接** — Kinna：连接表、租约、Ack/Resync 投递水位、单客户端单连接、上行限流、健康检查
- **网关** — YARP 反向代理；路由自动生成、短名可配置；RS256 公钥验签 + `x-request-token` HMAC 签名
- **跨服务通信** — HTTP + gRPC，服务发现，`x-viv-*` 上下文透传
- **可观测性** — `/health` + `/alive`、`Viv.*` Meter、`IVivMeter` 进程内读数、db/redis/mq 链路 span、慢查询日志
- **工程化** — 中央包管理、Aspire 编排、OpenTelemetry + Seq、TickerQ 调度、源生成器、CLI

---

## 目录

- [快速开始](#快速开始)
- [配置与凭据](#配置与凭据)
- [认证与登录中心：SignGate](#认证与登录中心signgate)
- [架构](#架构)
- [框架用法](#框架用法)
- [测试与 CI](#测试与-ci)
- [约定与文档](#约定与文档)

---

## 快速开始

### 环境依赖

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- PostgreSQL 16+ 或 SQL Server 2022+
- Redis 7.x 或 Garnet 2.x（RESP 兼容，按 `CacheOption.CacheProviderType` 选）、RabbitMQ 4.x 或 Pulsar（按 `NanaOption.Provider` 选；不用的子系统可以不配，对应节点写 null）

依赖中间件可以用 [docker/docker-compose.yml](docker/docker-compose.yml) 一键拉起（Seq / Redis / Garnet（`--profile garnet`）/ SQL Server / RabbitMQ / EMQX / Caddy）。
**它只管中间件，不含业务服务** —— API / Worker / Gateway 一律由 Aspire 编排启动，职责见 [docker/README.md](docker/README.md)。

### 构建与启动

```bash
# 构建全量（诊断用：-m:1 -nodeReuse:false 可避开并发编译的文件锁问题）
dotnet build Viv.slnx

# 一键启动全部服务（Aspire 编排，含 SignGate 与网关）
dotnet run --project src/Vivian/Viv.Aspire/Viv.Aspire.AppHost

# 或单独启动
dotnet run --project src/Vivian/Viv.Apex.Api
dotnet run --project src/Vivian/Viv.Apex.Worker
dotnet run --project src/Vivian/Viv.Aspire/Viv.Aspire.Gateway

# 全量测试
dotnet test Viv.slnx
```

### 本地启动 SignGate 前需要准备的配置

`Viv.SignGate.Api` 入库的 `appsettings.json` 里密钥与连接串为空串，新机器 clone 后需要自备 `appsettings.Development.json`（已被 `.gitignore` 排除）：

- `VivOptions.EnvOption.InternalToken`：与 Apex、Herta、网关使用同一个值（内部请求与内部签发校验都认它）
- `VivOptions.TokenOption.PrivateKey`、`PublicKey`：一对匹配的 RSA PEM；私钥只放 SignGate
- `VivOptions.CacheOption.RedisOptions.ConnectionString`：会话与刷新锁使用的 Redis，与其它宿主共用一个库即可
- `SignGateOption.Providers`：沿用仓库默认的 `apex ← viv.apex.api`、`herta ← viv.herta.api`

Apex / Herta 的 `appsettings.Development.json` 里把 `VivOptions.TokenOption.PublicKey` 填成同一份公钥。本地生成一对密钥：

```bash
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out signgate_private.pem
openssl pkey -in signgate_private.pem -pubout -out signgate_public.pem
```

JSON 配置中 PEM 的换行需要写成 `\n`。SignGate 自身也要配置 `PublicKey`（用于本宿主的 JwtBearer 注册与 JWKS 发布），只是额外持有 `PrivateKey`。

### 中央包管理

所有 NuGet 版本集中在根目录 [Directory.Packages.props](Directory.Packages.props)，各项目 `<PackageReference>` 不写 `Version`；已开启 `CentralPackageTransitivePinningEnabled`。

---

## 配置与凭据

### 凭据不入库

已入库的 `appsettings.json` 里，凭据类字段一律是空串：

```
TokenOption.PrivateKey、EnvOption.InternalToken、S3Option.AccessKey/SecretKey、
LogOption.SeqApiKey、CacheOption.RedisOptions.ConnectionString/Password、
DatabaseOption.MasterConnectionString、NanaOption.RabbitMq.Password/SagaConnectionString
```

三处来源按环境补：

1. **本地开发** — `appsettings.Development.json`（`.gitignore` 已排除）。按层级合并：同名键覆盖，没写的键仍取 `appsettings.json`；把整个节点写成 `null` 才会整体清空。新机器 clone 后没有这个文件，需要自备。
2. **生产** — 环境变量，层级用双下划线：`VivOptions__TokenOption__PrivateKey`（仅 SignGate）、`VivOptions__TokenOption__PublicKey`（所有宿主）、`VivOptions__EnvOption__InternalToken`、`VivOptions__DatabaseOption__MasterConnectionString`。
3. **不要写回 `appsettings.json`** —— 那份是共享且会提交的。

密钥分工要守住三条：

- **私钥只放 SignGate**；Apex、Herta、Worker、网关只配 `PublicKey` 验签。
- **`InternalToken` 全链路同值**：网关、各业务服务、SignGate 必须一致，内部签发请求靠它验签。
- **缺 `PublicKey` 的 API 宿主不会注册 JwtBearer**（等同匿名服务，`[Authorize]` 无意义）；网关与需要鉴权的服务必须配置。

### 宿主标识

`EnvOption` 里决定“我是谁、显示成什么、挂在网关哪个前缀下”：

```jsonc
"EnvOption": {
  "Env": 0,
  "ServiceName": "viv.apex.api",     // 服务标识（x-viv-servicename），SignGate 的 CallerServices 白名单也认它
  "DisplayName": "Viv Apex API",     // OpenAPI / Scalar 标题，缺省回落 ServiceName
  "ShortName": "apex",               // Scalar 里的网关前缀，缺省不设（等同直连服务）
  "MachineId": 2,
  "InternalToken": "",
  "TrustedProxies": ["172.16.0.0/12"] // 反向代理 / 网关网段；非 Development 不配就只信任 loopback
}
```

> **`Env` 不是宿主环境。** CORS、`X-Forwarded-*` 的信任判定只看 `ASPNETCORE_ENVIRONMENT`（`IHostEnvironment`），
> 不看这里的 `Env` —— 入库的 `appsettings.json` 写的是 `0`(Development)，生产容器照搬配置不会因此放开跨域或信任任意转发头。
> 未签名内部头的逃生开关（`AllowUnsignedInternalTrust`）现在要求**两个条件同时成立**：
> `EnvOption.Env` 与宿主环境都是 Development，所以「照搬配置 + 带开关」在生产会直接启动失败，而不是静默放行。
>
> `Env` 仍参与内部信任、密钥校验等业务分档，枚举值是 `0=Development / 1=Test / 2=PreRelease / 3=Production`。
> **生产必须用环境变量覆盖成 `3`**（`VivOptions__EnvOption__Env=3`），并同时设 `ASPNETCORE_ENVIRONMENT=Production`。
>
> **容器 / 反向代理部署**：非 Development 下未配 `TrustedProxies` 时只信任 loopback，Docker 网段来的
> `X-Forwarded-*` 会被丢弃，客户端 IP 退化成代理 IP（限流按代理 IP 分区 = 所有人共用一个桶）。
> 网关与服务都要配，例如 `VivOptions__EnvOption__TrustedProxies__0=172.16.0.0/12`；
> 网段按实际 `docker network inspect` 结果填，配错只会让转发头失效，不会放开信任。

> `ShortName` 只影响本服务自己的文档展示，**不参与网关路由**。网关的短名在网关自己的 `VivGateway:ShortNames` 里配（见 [网关](#网关)）。

---

## 认证与登录中心：SignGate

**所有 token 由 `Viv.SignGate.Api` 统一签发。** 账号表和凭据校验仍留在各自业务域，SignGate 只负责认证编排之后的签发与会话管理；业务服务不再持有能签 token 的私钥。

### 职责边界

| 角色 | 职责 | 持有的密钥 |
|---|---|---|
| 业务 provider（Apex / Herta） | 保留账号表、口令校验、App 授权校验；登录成功后调用 `ISignGateClient.MintAsync` 换取 token；刷新/注销转发中心 | 只配 `PublicKey` |
| SignGate（`Viv.SignGate.Api`） | 校验调用方内部签名与 provider 白名单；创建会话；签发 access / refresh token；刷新轮换；注销吊销；发布 JWKS | 唯一持有 `PrivateKey` |
| 网关 / 下游服务 | 本地验签，回填 `x-viv-*` 上下文头；不签发、不在请求路径里回源中心 | 只配 `PublicKey` |

### 流程

```
登录：
客户端 → Apex/Herta 的登录接口
       → provider 校验账号口令 + App 授权（账号数据不离开本域）
       → ISignGateClient.MintAsync（携带 x-viv-servicename + x-request-token 内部签名）
       → SignGate 校验内部签名与 provider 白名单
       → Redis 写入会话（存 refresh 哈希，不存业务资料）
       → 返回 { AccessToken, RefreshToken, 过期时间, SessionId }

刷新：
客户端 → provider 的 refresh 接口
       → SignGate /refresh（分布式锁内原子轮换 refresh token，旧凭证立即失效）
       → Apex 额外复核 AppId / UserType / UserId 与账号状态

注销：
客户端 → provider 的 logout 接口 → SignGate /logout → 吊销会话
```

### SignGate 端点

| 端点 | 说明 |
|---|---|
| `POST /api/signgate/token/internal/mint` | 内部签发，仅接受通过 `x-request-token` 校验、且在 `SignGateOption.Providers[].CallerServices` 白名单内的调用方 |
| `POST /api/signgate/token/refresh` | 刷新令牌轮换并重新签发 access token；access token 默认 30 分钟 |
| `POST /api/signgate/token/logout` | 按刷新令牌吊销会话 |
| `GET /.well-known/jwks.json` | 导出公钥 `n` / `e` / `kid`，供验签方获取公钥 |

### Token 声明

- `userId` / `userName` / `AppId` / `SubjectId` / `UserType`（`EmUserType` 数值）、角色列表
- `Provider`：签发来源（`apex` / `herta`）
- `SessionId`：会话 Id，与 Redis 中的会话记录对应
- `SubjectId` 统一表示**目标应用的数据隔离键**：Apex 管理端映射为归属主体（平台账号取 `VivSubject.PlatformId`），Herta 映射为 `RealmId`，由 provider 计算后传给中心

### 接入方式

客户端调用方（Apex / Herta）只引用 `Viv.SignGate.Proxy`，不引用服务端 `Viv.SignGate.Core`：

```csharp
builder.Services.Configure<SignGateClientOptions>(
    builder.Configuration.GetSection(SignGateClientOptions.SectionName));
builder.Services.AddVivSignGateClient();

// 业务登录
var minted = await _signGate.MintAsync(new MintTokenRequest
{
    Provider = "apex",
    UserType = (int)user.UserType,
    UserId = user.Id,
    AppId = clientAppId,
    SubjectId = ResolveSubjectId(user),
    UserName = user.Name ?? string.Empty,
    Roles = roleCodes,
});
```

SignGate 宿主侧：

```csharp
builder.Services.Configure<SignGateOptions>(builder.Configuration.GetSection("SignGateOption"));
builder.Services.AddVivSignGate();
```

`SignGateClientOption` 配置：`BaseUrl` 默认 `http://viv-signgate-api`（Aspire 服务发现解析，非 Aspire 部署必须改成显式地址）、`TimeoutSeconds` 默认 10。调用失败统一返回 `SignGateResult.Failed`，不抛异常、也不降级为本地签发。

---

## 架构

### 总览

```
                  ┌─────────────────────┐
                  │  Viv.Aspire.AppHost  │   Aspire 统一编排
                  └──────────┬──────────┘
                             │
                  ┌──────────▼──────────┐
                  │  Viv.Aspire.Gateway  │   YARP + 限流 + 输出缓存 + 上下文头透传
                  └──────────┬──────────┘
                             │
        ┌────────────────────┼────────────────────┐
        │                    │                    │
  ┌─────▼─────┐      ┌───────▼──────┐    ┌────────▼──────┐
  │ Apex.Api  │      │ DeepRed.Api  │    │ Herta.Api     │   Vivian 应用层
  │Apex.Worker│      │D.R.Worker    │    │ Herta.Link    │
  │Coser.Api  │      │Mobius     │    │ (SignalR)     │
  └─────┬─────┘      └───────┬──────┘    └────────┬──────┘
        │                    │                    │
        └────────────────────┼────────────────────┘
                             │  登录 / 刷新 / 注销（内部签发）
                    ┌────────▼────────┐
                    │  Viv.SignGate   │  唯一签发者：RS256、会话、刷新轮换、JWKS
                    │      .Api       │
                    └────────┬────────┘
                             │
     ┌───────────┬───────────┼───────────┬────────────┐
     │           │           │           │            │
 ┌───▼───┐ ┌─────▼─────┐ ┌───▼───┐ ┌─────▼─────┐ ┌────▼────┐
 │ Momo  │ │   Nana    │ │ Redis │ │   Skirk   │ │  Kinna  │  Banshee 框架层
 │EF+Dao │ │Wolverine  │ │缓存/锁│ │Outbox     │ │ 长连接  │
 │多租户 │ │+传输子模块│ │+会话  │ │Inbox/任务 │ │         │
 └───────┘ └───────────┘ └───────┘ └───────────┘ └─────────┘
```

### 请求链路

```
客户端携带 SignGate 签发的 JWT（RS256）
 → 网关：剥离客户端伪造的 x-viv-* 头与 query 身份参数 → 用 PublicKey 本地验签
 → 从 claims 回填 x-viv-*（含 holder-id），HMAC-SHA256 签名写 x-request-token（≤300s）
 → 下游：VivContextMiddleware 验签通过才信任头 → IVivContext（AsyncLocal）
 → 数据层：EF 全局租户过滤 / Dapper 自动追加 AND TenantId = @TenantId
 → 返回：{ Code, Message, Data }（HTTP 恒 200）
```

上下文头：`x-viv-appid`、`x-viv-subjectid`（= TenantId）、`x-viv-userid`、`x-viv-servicename`、`x-viv-holderid`、`x-request-token`。
签名密钥是 `EnvOption.InternalToken`（网关与所有服务同值，不复用 JWT 签名密钥）。
SignalR/WebSocket 升级带不了 Authorization 头，用 `?access_token=<JWT>`。

### 项目结构

```
Viv/
├── src/
│   ├── Banshee/                              # 框架层
│   │   ├── Viv.Contracts/                    # 契约门面（特性 / 异常 / 静态工具 + 引用 Abstractions）
│   │   ├── Viv.Contracts.Abstractions/       # 枚举、接口、签名模型
│   │   ├── Viv.Delusion/                     # 工具：类型扫描、SafeMapper、加密、扩展
│   │   ├── Viv.Aoi/                          # DI 桥接（VivLocator）+ 内置容器 Paradox
│   │   ├── Viv.Engine/                       # 核心引擎：配置、AddViv、Worker / 桌面宿主、本地事件、自检
│   │   ├── Viv.Engine.Abstractions/          # 响应信封、FailDetector、EnvOptions
│   │   ├── Viv.Engine.Hosting/               # API 宿主：AddVivApi、中间件、过滤器、SSE
│   │   ├── Viv.Engine.Http/                  # Hosting 与 Gateway 共享的 HTTP 层（中间件、CORS、JWT 验签、限流模型）
│   │   ├── Viv.Engine.Gateway/               # 网关宿主：YARP 路由与网关限流
│   │   ├── Viv.Log/                          # Serilog / No-op + Seq
│   │   ├── Viv.Momo/                         # EF Core + Dapper 混合、读写分离、多租户、建表
│   │   ├── Viv.Momo.SqlServer/               # SQL Server 方言与 EF provider
│   │   ├── Viv.Momo.PostgreSQL/              # PostgreSQL 方言与 EF provider
│   │   ├── Viv.Nana.Abstractions/            # Nana 契约层（事件/信封/传输契约/配置 POCO/命名）
│   │   ├── Viv.Nana/                         # Wolverine 编排、本地队列、健康检查分派
│   │   ├── Viv.Nana.RabbitMq/                # RabbitMQ 传输
│   │   ├── Viv.Nana.Pulsar/                  # Pulsar 传输与租户路由
│   │   ├── Viv.Nana.Mqtt/                    # MQTT 设备接入
│   │   ├── Viv.Nana.Saga/                    # Saga 持久化
│   │   ├── Viv.Skirk/                        # 发件箱 / Inbox / 异步任务门面
│   │   ├── Viv.Skirk.Outbox/                 # Outbox（事务性投递）
│   │   ├── Viv.Skirk.Inbox/                  # Inbox（消费幂等）
│   │   ├── Viv.Skirk.AsyncTask/              # 异步任务：入队、认领执行、进度、取消
│   │   ├── Viv.Redis/                        # 缓存 + 分布式锁（Redis / Garnet 共用 RESP 栈，自动续期）
│   │   ├── Viv.Sandrone/                     # JWT（RS256）、S3、AI（AI 契约沿用 Contracts.Abstractions 命名空间）
│   │   ├── Viv.Keke/                         # HTTP 客户端与身份头
│   │   ├── Viv.Keke.Grpc/                    # gRPC 宿主与拦截器
│   │   ├── Viv.Keke.MagicOnion/              # MagicOnion 过滤器
│   │   ├── Viv.Kinna/                        # 长连接推送框架运行时（连接表、Ack/Resync、限流）
│   │   ├── Viv.Kinna.Abstractions/           # Kinna 契约层（会话/端口/配置/推送计划）
│   │   ├── Viv.Kinna.Hosting/                # 程序集级装配（装配类型自动扫 Hub 并装齐）
│   │   ├── Viv.Kinna.SignalR/                # SignalR 传输（Hub 基类、发送器、端点映射）
│   │   ├── Viv.Kinna.WebSockets/             # 原生 WebSocket 传输
│   │   ├── Viv.Clockwork/                    # TickerQ 调度
│   │   ├── Viv.Cli/                          # REPL + 命令自动发现
│   │   └── Viv.Odette/                       # 源生成器基类
│   │
│   ├── Vivian/                               # 应用层
│   │   ├── Viv.Entity/                       # 数据库实体（按领域分目录）
│   │   ├── Viv.Elysia/                       # 请求校验管线 + 操作日志 + 二维码 / Excel
│   │   ├── Viv.EventContracts/               # 跨服务事件定义
│   │   ├── Viv.Apex.Proxy/                   # 业务侧 gRPC 代理层（Ports + Contracts）
│   │   ├── Viv.Generators/、Viv.Meta/        # 应用源生成器与宿主
│   │   ├── Viv.Apex.Core|Api|Worker/         # Apex 领域
│   │   ├── Viv.DeepRed.Core|Entity|Api|Worker/ # DeepRed 领域
│   │   ├── Viv.Herta.Core|Api|Link/          # Herta（Link = SignalR）
│   │   ├── Viv.Mobius.Core|Api|Worker/    # Mobius 领域（Agent 编排）
│   │   ├── Viv.Coser.Api/                    # Coser（TickerQ）
│   │   ├── Viv.SignGate.Core/                # 登录中心服务端：令牌签发/会话/刷新/JWKS（仅服务端引用）
│   │   ├── Viv.SignGate.Proxy/               # 登录中心客户端契约与 HTTP 客户端（业务侧只引这个）
│   │   ├── Viv.SignGate.Api/                 # 登录中心宿主
│   │   ├── Viv.Toolbox/                      # 控制台工具箱（VivAppBuilder 实例）
│   │   └── Viv.Aspire/
│   │       ├── Viv.Aspire.AppHost/
│   │       ├── Viv.Aspire.Gateway/
│   │       └── Viv.Aspire.ServiceDefaults/
│   │
│   └── Test/                                 # 框架各项目单测 + Viv.Fakes（统一替身）
```

---

## 框架用法

### 一行启动：API / Worker / Gateway

```csharp
// ── API ──────────────────────────────────────────────
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddVivApi(mvc => mvc.Filters.Add<RequestFilterAttribute>());
builder.RunVivApi(app => app.MapDefaultEndpoints());

// ── Worker（消息消费者 / 后台任务）──────────────────
var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();
builder.AddVivWorker();
builder.Services.AddHostedService<Worker>();
builder.RunVivWorker();

// ── Gateway（YARP）───────────────────────────────────
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddVivGateway(ignoreSslErrors: builder.Environment.IsDevelopment());
builder.RunVivGateway(app => app.MapDefaultEndpoints());
```

`AddVivApi` 依次完成：绑定 `VivOptions` → Autofac 容器 → `AddViv()` → JWT（读取 `PublicKey` 验签）→ MVC/JSON/CORS/OpenAPI → 编码注册。
标题与网关前缀取自 `EnvOption.DisplayName` / `ShortName`，宿主代码不再传名字。
`RunVivApi` 的 `configure` 回调可追加端点（`app.UseTickerQ()`、`app.MapHub<ChatHub>("/chat")` 等）。
装配阶段会打一行模块摘要（见下方 [`VivOptions` 各段](#vivoptions-各段)）。

### `VivOptions` 各段

| 段 | 作用 | 备注 |
|---|---|---|
| `EnvOption` | 环境、服务标识、`InternalToken`、`DisplayName`/`ShortName` | `InternalToken` 网关与服务必须同值 |
| `DIOptions` | 自动注册的扫描规则集合（数组，元素按程序集 + 命名空间 + 类名过滤，多条取并集） | 与 `IDependency` 标记共同构成注册来源 |
| `CacheOption` | Redis / Garnet（RESP 兼容）连接、模式、多库分配 | Redis 支持 Standalone / Cluster / Sentinel；Garnet 需 `--lua`，无 Sentinel |
| `LogOption` | Serilog、Seq | `LogType` 非 Serilog = 静默实现（仍注册 `ILoggerContract`） |
| `DatabaseOption` | 方言、读写分离、实体扫描、慢查询阈值 | Outbox / Skirk / Inbox 的前置 |
| `NanaOption` | MQ 传输（`Provider`: RabbitMq/Pulsar）+ `RabbitMq`/`Pulsar` 子配置、消费类型、重试、Saga | |
| `OutboxOption` | 发件箱投递器、保留期 | `EnableDispatcher = false` = 只写不投 |
| `InboxOption` | Inbox 清理保留期 | 真门是 `DatabaseOption`，见下方例外 |
| `MqttOption` | MQTT 连接 | 与 `NanaOption` 独立，互不影响 |
| `TokenOption` | RS256 密钥（`PublicKey` / `PrivateKey` / `KeyId`）、有效期、签发方/受众 | 私钥只在 SignGate；关掉后 `ITokenService` 回落 `NoneTokenService` |
| `TickOption` | TickerQ 调度 | 模块名是 `Scheduler`，摘要里按后者显示 |
| `KekeOption` | HTTP / gRPC 服务端 | `GrpcOption.Port` 需要独立端口 |
| `CorsOption` | 允许的 Origin | 未配置时：Development 回显任意 Origin（局域网访问 dev server 需要），其余环境不放行任何跨域来源 |
| `S3Option` | 对象存储 | 关掉后 `IS3Service` 解析不到 |
| `SkirkOption` | 异步任务（`EnableWorker` 决定本宿主跑不跑） | |

`SignGateOption`（`RefreshTokenDays`、`Providers[].Name/CallerServices`）与 `SignGateClientOption`（`BaseUrl`、`TimeoutSeconds`）是独立配置节，只被 SignGate 与登录调用方使用，见 [认证与登录中心](#认证与登录中心signgate)。

**每个模块配置段都有 `IsEnabled`（默认 `true`）**，它和「节点为 null」是两码事：

| 配置写法 | 含义 | 装配 |
|---|---|---|
| 节点不写 / 显式 `null` | 没配 | 不装 |
| `"IsEnabled": false` | 节点留着（配置照样能注入、能读），但这个进程不装 | 不装 |
| 省略或 `true` | 启用 | 装 |

入库的 `appsettings.json` 一律显式写出来，读的人不必猜哪个模块开着：

```jsonc
"DatabaseOption": {
  "IsEnabled": true,          // 省略也是 true；写出来是为了配置自解释
  "DatabaseSource": 0,
  "MasterConnectionString": ""
},
"TickOption": {
  "IsEnabled": false          // 节点留着但不装 —— 比写成 null 更能说明「确定不要」
}
```

例外三处：`TokenOption` 永不 skip（关掉后 `ITokenService` 回落 `NoneTokenService`，不然构造注入它的服务全解析失败）；`Inbox` 的真门是 `DatabaseOption`，`InboxOption` 缺席也算启用；`HealthChecks` 恒装（`AddHealthChecks()` 是 `/health` 端点存在的前提）。

装配完成会打一行摘要，启用/跳过分列、跳过项带原因：

```
Viv 模块装配：启用 11 [Log, Keke, Cache, Nana, Database, HealthChecks, Inbox, Token(jwt), S3, LocalEvent, OtherServices]；
             跳过 5 [Mqtt(未配置), Outbox(未配置), Skirk(未配置), Kinna(未配置), Scheduler(IsEnabled=false)]
```

「配了但没生效」是第一类排障问题 —— 日志直接说清是没配，还是被 `IsEnabled = false` 关掉的。清单只在 `Viv.Engine/VivModules.cs` 一处维护，加模块只改那张表。

### DI 注册与启动自检

两条注册路径并存：

- **`DIOptions` 扫描** —— 数组里每条规则按程序集 + 命名空间 + 类名后缀匹配，并集后注册为 Scoped（服务 / 仓储不区分，只是命名习惯）
- **`IDependency` 标记** —— 实现类自己声明，可配 `[VivDependency(Lifetime = ..., AsSelf = ..., tag)]` 控制生命周期、自注册、keyed 注册（如按用户类型、客户端技术栈取不同实现）

启动时会做一次**漏注册自检**：名字以 `Service` / `Repository` 结尾、却既没实现 `IDependency` 也不在扫描范围内的类，直接抛异常并点名 —— 否则要等到某个接口解析失败才发现，现场看不出是谁漏了。测试项目与 `Viv.Fakes` 不参与自检。

### 数据库 Momo

```csharp
public class UserService : IUserService
{
    private readonly IMomoDbContext _db;
    public UserService(IMomoDbContext db) => _db = db;

    public async Task<VivApiResult> GetByIdAsync(long id)
    {
        var user = await _db.FindAsync<User>(id);       // 自动租户隔离
        return user is not null
            ? VivApiResult.Success(user)
            : VivApiResult.Failed("用户不存在");
    }
}
```

内置：读写分离、`ITenant` 租户过滤、`ISoftDeleted` 软删除、事务三件套、`SyncTableAsync` 按实体同步表。

> [!IMPORTANT]
> `SchemaSynchronizer` 只建/改表，**不生成索引**。唯一索引要手工 DDL；`SyncTableAsync` 也不在启动路径上（Toolbox 的 `initviv` 命令才会触发）。

### 消息：Nana / Outbox / Skirk

**发布订阅**：事件进 fanout 交换机 `{EventName}Exchange`，每个订阅服务一条独立队列各收一份；同服务只处理一次由消费锁 `nana:{ServiceName}:{EventType}:{MessageId}` 保证。

```csharp
// 事务性投递：与业务写入同一个本地事务，提交后才可能被投递
await _outbox.EnqueueAsync(new SendMessageEvent { /* ... */ });

// 消费
public class UserCreatedConsumer : VivConsumer<UserCreated>
{
    public UserCreatedConsumer(VivConsumerDependency dependency) : base(dependency) { }

    public override Task<SubscribeResult> ReceiveMessageAsync(
        NanaEnvelope<UserCreated> message, CancellationToken ct = default)
        => Task.FromResult(SubscribeResult.Success());
}
```

**异步任务（Skirk）**：长任务持久化到 `VivAsyncTask`，Worker 原子认领后执行，支持进度上报与协作式取消。数据库是唯一账本：认领、租约、重试、取消、清理都由它负责，多副本安全。

宿主分工靠 `SkirkOption`：

| 宿主 | `IsEnabled` | `EnableWorker` | 作用 |
|---|---|---|---|
| Api | `true` | `false` | 入队 / 查询 / 取消，不轮询不执行 |
| Worker | `true` | `true` | 轮询认领、执行、心跳、清理；多副本由数据库原子认领保证不重复 |
| 只需回报进度的 MQ 消费端 | `true` | `false` | 调 `ReportProgressAsync` 更新进度；要求与任务表连同一个库 |

```csharp
var taskId = await _tasks.EnqueueAsync("export-users", new ExportParams(tenantId), idempotencyKey: $"{userId}:export:{tenantId}");
// 处理器
public class ExportUsersHandler : VivAsyncTaskHandler<ExportParams>
{
    public override string TaskType => "export-users";
    protected override async Task ExecuteAsync(ExportParams? request, IVivAsyncTaskContext context, CancellationToken ct)
    {
        for (var i = 0; i < 100; i++)
        {
            context.ThrowIfCancelRequested();
            await context.ReportAsync(i + 1, 100, "导出中");
        }
    }
}
```

**跨进程上报进度**：当任务把实际工作投递到 MQ、由消费端回报进度时，业务消息里带上 `context.TaskId` 与 `context.Attempt`，消费端注入 `IVivAsyncTask` 调用：

```csharp
await _tasks.ReportProgressAsync(taskId, percent, "处理中", attempt);
// 或按已完成/总数上报
await _tasks.ReportProgressAsync(taskId, doneCount, totalCount, "处理中", attempt);
```

该接口只更新 `Progress / TotalCount / DoneCount / ProgressMessage`，不碰状态、租约与尝试次数；SQL 只命中 `Status = Running`（传了 `attempt` 时还要求 `Attempt` 相同）。未命中返回 `false`，调用方忽略即可：任务已终态或重试后迟到的旧消息不会把进度写乱。进度是尽力而为的展示信息，不要基于它做业务判断，也建议按批上报而不是逐条上报。

### 缓存与分布式锁

```csharp
await _redis.AddAsync("key", value, TimeSpan.FromMinutes(5));
await _lock.AcquireLockWithExecuteAsync("biz:order:42", TimeSpan.FromSeconds(30), async () =>
{
    /* 临界区 */
    return true;
});
```

Redis 故障时读路径回源数据库、取锁走回源兜底；写路径仍抛 `VivConnectionException`（映射 `-502`）。

### 跨服务通信：Keke

- **HTTP**：`AddVivGrpcClient` 同源的客户端封装，透传 `x-viv-*` 并签名
- **gRPC**：`[BindServiceMethod]` 实现自动发现并映射；客户端 `GrpcChannel` 走 HTTP/2
- **端口约束**：明文下 `Http1AndHttp2` 只认 TLS/ALPN，因此 **REST 与 gRPC 必须分端口** —— gRPC 端口严格 HTTP/2，REST 端口强制 HTTP/1.1。浏览器/curl 直接访问 gRPC 端口会得到 `An HTTP/1.x request was sent to an HTTP/2 only endpoint`

### 长连接：Kinna

> 模块级设计与用法详述见 [`src/Banshee/Viv.Kinna/README.md`](src/Banshee/Viv.Kinna/README.md)（架构、生命周期、协议、配置全表、接入清单、排障）。本节只留速查。

一个 Hub 一套运行实例，进程内连接表按 `(SubjectId, UserId)` 与 `(AppId, SubjectId, UserId)` 双索引：

```csharp
using Viv.Kinna.Extensions;
using Viv.Kinna.Hosting;

public sealed class HertaKinnaAssembly;      // 装配类型：只圈定 Hub 所在程序集

builder.Services.AddKinnaFromAssembly<HertaKinnaAssembly>(options =>
{
    options.IdentityResolver = typeof(MyIdentityResolver<>);   // 开放泛型 → 按 Hub 闭合
    options.Admission = typeof(MyKinnaAdmission<>);
});
// ...
app.MapKinnaHubs();                          // 按已装配 Hub 清单统一挂 SignalR + 原生 WS 端点
```

- 扫描只认「继承 `KinnaHubBase<Self>` 的具体 Hub」：新增 Hub 只写 Hub 类（+ 配置数组一项），宿主不改代码；漏继承基类会在启动期告警，漏配身份解析 / 准入仍是默认实现则由 `KinnaAssemblyPortGuard` 拒绝启动
- 每个 Hub 固定按 `AddKinna → AddKinnaSignalR → AddKinnaWebSockets → AddKinnaPusher` 装配，调用端不用记传输注册顺序
- 需要单步控制时仍可退回显式写法：`AddKinna<THub>()` + `AddKinnaSignalR<THub>()` + `AddKinnaWebSockets<THub>()`

- **Ack / Resync**：客户端确认已收到的消息，重连时拿水位判断是否补拉；存储走 `IKinnaDeliveryStore<THub>` 端口，业务侧决定落库还是落缓存。`Ack` 回 `KinnaAckResult`（`Accepted` / `Throttled` / `UnknownConnection` / `Failed`），客户端据此决定要不要重报
- **单客户端单连接**：按 AppId 判，新连接登记时摘掉同租户同用户的旧连接（本副本内）
- **跨副本踢人**：`KickUserEverywhereAsync` / `KickClientEverywhereAsync` / `KickSubjectEverywhereAsync` 先踢本机、再广播，其余副本收到指令只踢本机连接 —— 封号、强制下线不再受「用户连在哪台机器上」影响。三档粒度靠 `KinnaKickCommand` 的 `UserId` / `AppId` 是否为 0 区分：`UserId=0` 整租户、`AppId=0` 该用户所有客户端（封号）、`AppId>0` 只踢某一端（token 泄露、某端版本有问题要强制重新登录）。广播走 `IKinnaKickBus<THub>` 端口（框架不引 Redis），宿主用 Redis pub/sub 实现（`RedisKinnaKickBus`，频道 `kinna:kick:{Hub}`），没注册端口时退化成只踢本机。**不用业务事件总线**：封号要立刻生效，和业务消息抢同一条队列时积压会把「立即」拖成分钟级；而丢一条的代价只是该用户多连一个租约周期（Ping 拿不到续租会自己断）。**收到指令是串行处理的**：Redis 的接收线程会并发回调，实现在下发线程上只入队（有界 256，满了丢新的并记 `kinna.kick.remote.dropped`），另起单读者按序交给处理器 —— 两条指令同时跑会同时摘同一批连接、软踢帧交错写进待发队列。**绝不能在下发线程上 `await`**：那是全进程共用的，一个频道堵住，别的 Hub 的订阅也一起收不到消息
- **健康检查 / 上行限流**：`Ping`/`Ack`/`Resync` 按连接限流，被挡的 Ping 回 Pong 但不续租，被挡的 Resync 回 `Throttled` 且不要求补拉

#### 原生 WebSocket（小程序 / 嵌入式设备）

SignalR 客户端依赖 `XMLHttpRequest`、`fetch`、`EventSource` 和 `window`，微信小程序这类运行时引不进来。
Kinna 在同一进程里再挂一个原生端点，和 Hub 共用连接表、组表与投递器：

```csharp
using Viv.Kinna.Extensions;
using Viv.Kinna.Hosting;

builder.Services.AddKinnaFromAssembly<HertaKinnaAssembly>(options =>
{
    options.IdentityResolver = typeof(MyIdentityResolver<>);
    options.Admission = typeof(MyKinnaAdmission<>);
    options.ConfigureHub = (hubType, hubOptions) =>
    {
        // 配的是下游路径，不带网关的 /ws 前缀（网关把 /ws/{短名}/** 改写成 /**）
        if (hubType == typeof(ChatHub)) hubOptions.WebSocketPath = "/chat-ws";
        hubOptions.EnableSignalR = true;       // PC 走 Hub；只服务小程序/嵌入式设备时置 false
    };
});
// ...
app.MapKinnaHubs();                          // 统一挂所有已装配 Hub 的 SignalR + 原生 WS 端点
```

- **只跑原生 WS**：`EnableSignalR = false` 后 `MapKinnaHub` 变成空操作（即使这行没删也不会把 `/hubs/*` 暴露出去），`AddKinnaSignalR` 的发送器原样透传内层，不解析 `IHubContext<THub>`；查不到本机连接的目标直接丢弃并记 `kinna.send.orphaned{reason=signalr_disabled}`。**两个开关都关掉**（`EnableSignalR=false` 且 `WebSocketPath` 为空）时这个 Hub 没有任何接入方式，装配会话时会打一条 `Warning` —— 服务照常启动、健康检查照常通过，不主动报就只能等业务方发现「推送发出去没人收」
- **子协议**：客户端可声明 `kinna.v1`（`Sec-WebSocket-Protocol`），服务端回**客户端声明的原串**（子协议 token 大小写敏感，回常量会让严格客户端拒绝握手）。**当前只有 v1 一个版本，没有任何多版本分派**：客户端按最新设计声明 `kinna.v1`；不声明就按 v1 处理（没有版本信息时的默认值），声明了但一个都不认识直接 `400`（`kinna.ws.rejected{reason=subprotocol}`）—— 宁可在 101 之前拒掉，也不让它连上之后用错格式发帧、被当脏帧静默丢弃（表现成「连上了但什么都没反应」，比 400 难查得多）
- **上行**：`{"type":"ping"}`、`{"type":"ack","ids":[1,2]}`、`{"type":"resync","lastMessageId":100}`，不认识的指令忽略
- **并发**：`ping` 走旁路（读循环不排队，最多 4 个在途，超了丢弃本次），`ack` / `resync` 进有界队列（`WebSocketSerialQueueCapacity`，默认 64）由单读者按序处理 —— 读循环绝不等指令跑完，也绝不等队列腾位置。队列满时新来的那条直接丢弃并回 `Throttled`（`kinna.ws.inbound.dropped{method}`，标签只取 `ack` / `resync` / `other`），读循环继续读。**不能在这里做背压**：一等就是读循环停在原地，排在后面的心跳连读都读不出来，客户端收不到 Pong 判定掉线重连，重连风暴反过来把存储压得更死，越忙越断。丢的是回执不是消息 —— 水位不推进，客户端稍后重报即可
- **挂载**：`MapKinnaWebSocket<THub>(configure: e => e.RequireRateLimiting("ws"))` 能给终结点挂宿主策略 —— 限流、授权、OpenAPI 标签都读 endpoint 元数据，没有这个入口这层壳就是策略黑区
- **下行**：`{"method":"ReceiveMessage","args":[{...}]}`，方法名与 `KinnaClientMethods` 一致
- **分流**：`IKinnaClientSender` 按连接归属选传输（查表而不是看 Id 前缀），业务代码不需要知道客户端用哪种
- **准入**：`IKinnaIdentityResolver<THub>` 与 `IKinnaAdmission<THub>` 两套传输共用同一份实现，换客户端不能换判定
- **慢客户端**：单连接有界队列（`WebSocketQueueCapacity`，默认 512），满了直接断开（`kinna.ws.closed{reason=queue_full}`），客户端重连后走 Resync
- **失效连接**：`Ping` 回 `alive:false`（表示服务端已不认这条连接）后服务端主动发关闭帧断开，客户端据此重连重新登记；关闭帧和下行帧走同一个写者排队，不会出现「只断线、不说明原因」
- **关闭顺序**：收到对端 Close / 判定失效 / 帧过大时，先把连接标记为 closing，再排空串行队列、最后排关闭帧 —— 关闭帧一入队写循环就封队列，在途的 Ack 回帧只能丢弃（协议上收到 Close 后也不许再发数据帧）；不先标记的话，这些回帧会入队失败并触发 `Unbind→Abort`，把还没被客户端读走的关闭握手掐成 `1006`
- **握手帧先于一切业务帧**：`Connected` 由 `RegisterAsync` 的 `onRegistered` 回调在**加组之前**发出 —— 加组一完成群推送就可能到达，晚发的握手帧会排在业务帧后面
- **停机**：`ApplicationStopping` 给本机每条连接补一个 `1012 Service Restart` 再断（最多等 500ms 让帧写出去），客户端据此退避重连；不补的话只能拿到 `1006`，会被当成网络故障立刻重连，滚动发布期间整个机群一起撞上来。慢客户端连 1012 都塞不进队列时直接硬断，不参与等待（`shutdown_unsent`）
- **时限**：`WebSocketCloseTimeout`（5s，等关闭帧写出去的上限）、`WebSocketTerminateGrace`（1s，软踢后排空的宽限）、`WebSocketShutdownGrace`（500ms，停机补 1012 的等待）。后两个必须短于第一个，配反了启动即报错 —— 否则先到的宽限会把还在等的关闭帧判成失败（`close_timeout` 虚高）
- **指标**：`kinna.connections` 带 `transport` 标签区分两套传输；`kinna.ws.rejected{reason}` 记 Upgrade 前的拒绝，`kinna.ws.closed{reason}` 记关闭原因（`client` / `queue_full` / `frame_too_large` / `send_failed` / `close_timeout` / `expired` / `terminated` / `shutdown` / `shutdown_unsent`）；`kinna.ws.inbound.dropped{method}` 记有序队列满而被丢弃的上行帧，标签只取 `ack` / `resync` / `other`（不能直接用上行帧里的 `type`：那是客户端可控的任意字符串，每个新值都是一条新的时间序列）；和 `kinna.uplink.throttled` 的配额限流不是一回事：那个是客户端发太快，这个是服务端排不下；`kinna.presence.failed{op}` 记在线态写入失败（`online` / `offline` / `renew`），在线态只降级、不挡连接也不挡心跳；`kinna.send.orphaned{reason}` 记没写出去就丢了的下行帧（`signalr_disabled` 没有兜底通道、`websocket_queue_full` 待发队列满，后者专指软踢帧挤不进去 —— 客户端只会看到断线，看不到被踢的原因）；`kinna.kick.remote.dropped` 记收到但排不下的跨副本踢人指令；`kinna.ack.failed` / `kinna.resync.failed` 记上行被下游存储拖垮的次数（都不拆连接，降级成「重报」/「要求补拉」）
- **两套共存**：PC 走 SignalR、小程序走原生 WS，只要两者 AppId 不同就不会触发「单客户端单连接」互踢；
  同一用户从两端上线会各收一份推送。`WebSocketPath` 留空即不启用原生 WS，只跑 SignalR 的部署不受影响。

### 可观测性

- **健康检查** — `/health`（全检查）、`/alive`（只判进程）
- **指标** — Meter `Viv.Momo` / `Viv.Redis` / `Viv.Nana` / `Viv.Outbox` / `Viv.Kinna`；`IVivMeter` 提供进程内读数（给管理后台用）。发件箱 meter 名仍是 `Viv.Outbox`
- **链路追踪** — `ActivitySource: Viv`：`db.query`、`redis.command`、`mq.publish`；消费侧用 Wolverine 自带源
- **慢查询** — `SlowQueryThresholdMs`（默认 1000，0 = 关），超阈值记 Warning

### 统一响应

```json
{ "code": 200, "message": "请求处理成功", "data": { } }
```

业务成败看 `Code`，与 HTTP 状态码无关（业务失败也是 HTTP 200）。区间：`2xx` 成功、`-2xx` 参数/业务、`-4xx` 身份、`-5xx` 系统（`-501` 数据库 / `-502` 缓存 / `-503` 消息队列）、`-6xx` 权限。

### 网关

路由从 Aspire 服务发现自动生成，零手写 JSON：

```
/{短名}/api/{**catch-all}             →  /api/{**catch-all}       标准 API（如 /apex/api/...）
/docs/{短名}/scalar/{**catch-all}     →  /scalar/{**catch-all}    Scalar 文档
/docs/{短名}/openapi/{**catch-all}    →  /openapi/{**catch-all}   OpenAPI 文档
/ws/{短名}/{**catch-all}              →  /{**catch-all}          WebSocket / SignalR
```

文档路由只放 `/scalar/**` 与 `/openapi/**` 两段：早期是全通配 `/docs/{短名}/**`，等于给下游任意路径
（含 `/api/**`）开了一条不经过限流的旁路。

`/ws` 路由保留全通配，是因为 Hub 的挂载路径由各服务自己决定（`MapKinnaHub<THub>("/chat")`），网关不掌握清单。
代价是 `/ws/{短名}/api/xxx` 在 HTTP 语义上也能打到下游 `/api/xxx`，所以这条路由**必须**依赖下游自身的
`[Authorize]`；网关侧的保障是：JWT 认证（`access_token` 查询参数只允许出现在 `/ws` 前缀下）+ 与 api 路由相同的限流策略。

**短名优先取网关配置**，没配才按服务名推断（`split('-')` 第二段；冲突时 `-api` 保留基础名、其余拼接剩余段）：

```jsonc
// Viv.Aspire.Gateway/appsettings.json
"VivGateway": {
  "ShortNames": {
    "viv-apex-api": "apex",
    "viv-herta-link": "hertalink"
  }
}
```

短名会拼进路由模板，因此启动时校验：只允许小写字母/数字/连字符，两个服务撞同一短名直接抛（报错点名双方），配成空串也报错。

网关只解析 JWT 并回填上下文头，**不强制鉴权**；鉴权由下游 `[Authorize]` 自己控制。
限流策略在 `viv.ratelimit.json` 的 `CustomRateLimit` 节里配，改文件后下一次请求即生效（热重载）。完整设计、字段表、扩展点与排障见 [docs/ratelimit-flow.md](docs/ratelimit-flow.md)。结构是
`DefaultRule`（对所有请求生效、无匹配条件）+ `Rules`（按服务短名 / 下游路径 / 方法匹配的具名规则）；一次请求命中多条就各记各的，
任一条超限即 429，不会因为配了接口规则就把默认规则替换掉。维度支持 `ip` / `user` / `appId` / `tenant` / `global` / `custom`：
`ip`、`global` 在认证前计（挡在 JWT 验签之前），`user`/`appId`/`tenant` 在认证后按 claims 计（匿名请求跳过这些规则）；
`custom` 在认证后由网关宿主注册的 `IVivRateLimitDimensionProvider` 取值（规则须配 `CustomDimension`；只开放分区键取值，
计数/叠加/降级仍由中间件统一处理）。
`Rules[].Path` 按**下游视角**写（如 `/api/chat/send`，支持 `*` / `{param}` 单段与 `**` 剩余任意段），模式只参与匹配、不进计数键；
`/docs/**` 与 `/ws/**` 不参与接口规则匹配，只受 `DefaultRule` 覆盖。`PermitLimit <= 0` 表示对应规则不限流。

```jsonc
// Viv.Aspire.Gateway/viv.ratelimit.json
{
  "CustomRateLimit": {
    "DefaultRule": { "Dimension": "ip", "PermitLimit": 100, "Window": 10, "QueueLimit": 2 },
    "Rules": [
      { "Name": "login-ip", "Path": "/api/account/apexLogin", "Methods": ["POST"],
        "Dimension": "ip", "PermitLimit": 10, "Window": 60 },
      { "Name": "chat-send-user", "Service": "herta", "Path": "/api/chat/send",
        "Dimension": "user", "PermitLimit": 5, "Window": 60 }
    ]
  }
}
```

**子服务声明限流**：控制器或 Action 上贴 `[VivRateLimit]` 即可，不必手写网关 JSON：

```csharp
[VivRateLimit("chat-send-user", Dimension = VivRateLimitDimension.User, PermitLimit = 5, Window = 60)]
[HttpPost("send")]
public Task<...> Send(...)
```

规则名可以省略：自动生成 `{controller}-{action}-{序号}`（控制器名去掉 `Controller` 后缀、动作名、全小写；同一动作上多个自动命名特性按声明顺序从 1 递增，显式指定 `Name` 的不占序号），网关盖章后最终规则名是 `{短名}-{controller}-{action}-{序号}`（如 `herta-chat-send-1`）。动作重载、同一动作多路由会导致自动命名重名，这种情况请显式指定 `Name`。启动期会校验：只能标在 `/api` 路由的接口上，`Window > 0`、`QueueLimit >= 0`、`Methods` 不含空值、`Dimension = Custom` 必须配 `CustomDimension`（非 Custom 不许配），规则名合法且服务内唯一，违反直接启动失败。

**自定义维度**（`Dimension = custom`）：在网关宿主注册一个取值器，按 `Name` 与规则的 `CustomDimension` 对应：

```csharp
public sealed class DeviceDimensionProvider : IVivRateLimitDimensionProvider
{
    public string Name => "device";

    // 返回计数键值；null/空白表示这次请求不适用该规则（跳过，不拒绝）
    public string? ResolveDimensionValue(HttpContext context)
        => context.Request.Headers.TryGetValue("X-Device-Id", out var value) ? value.ToString() : null;
}

// 网关宿主（AddVivGateway 之后）
builder.Services.AddSingleton<IVivRateLimitDimensionProvider, DeviceDimensionProvider>();
```

```csharp
[VivRateLimit("chat-device", Dimension = VivRateLimitDimension.Custom, CustomDimension = "device",
              PermitLimit = 10, Window = 60)]
[HttpPost("send")]
public Task<...> Send(...)
```

规则引用了没注册实现的 `CustomDimension` 会在编译期报错并忽略该规则；取值器抛异常按“取不到值”处理并告警（按维度名去重只告警一次），不会把请求变成 500。

**白名单**（`CustomRateLimit.Whitelist`，按维度豁免）：

```jsonc
"Whitelist": {
  "Ip": ["127.0.0.1", "::1", "10.0.0.0/8"],   // 单 IP 或 CIDR，IPv4/IPv6 都可
  "AppId": ["1001"],                          // JWT 的 AppId 原始值，精确匹配
  "UserId": ["u-123"],                        // JWT 的 sub / NameIdentifier 原始值
  "Tenant": ["501"]                           // JWT 的 SubjectId 原始值
}
```

- 命中白名单**只跳过同维度规则**：不计入次数、不写 Redis 计数键、不占本机配额；不跨维度生效（IP 白名单不豁免 user 规则，用户白名单也不豁免认证前的 IP 规则）——身份类白名单要等认证后才知道，认证前的防刷规则不能被未验签的 claim 绕过。想让某来源完全不受限就把涉及的维度都加白。
- IP 匹配会把 IPv4-mapped IPv6（`::ffff:10.0.0.1`）还原成 IPv4；非法 IP/CIDR、空条目在编译期记告警并忽略，合法条目与其它规则照常生效；配置热重载后白名单一起生效。`Global` / `Custom` 维度没有白名单。

**自定义放行判定**（极限场景兜底，框架只提供接口、无默认实现）：网关宿主注册 `IVivRateLimitGate`，认证后阶段在内置规则全通过之后、转发之前逐个调用；**只能否决**，返回 `Allow` 仍继续走内置规则与后续实现，第一个 `Deny` 短路回 429（带 `Retry-After`）：

```csharp
public sealed class MyGate : IVivRateLimitGate
{
    public string Name => "my-gate";

    public async ValueTask<VivRateLimitVerdict> CheckAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var blocked = await SomeCustomCheckAsync(context, cancellationToken);
        return blocked ? VivRateLimitVerdict.Deny(retryAfterSeconds: 30) : VivRateLimitVerdict.Allow;
    }
}

builder.Services.AddSingleton<IVivRateLimitGate, MyGate>();
```

实现抛异常或超时（`VivGateway:RateLimitGateTimeoutMilliseconds`，默认 1000）按放行处理并告警一次（按判定名去重），不会因为插件故障把请求变成 500 或卡死网关。想绕过内置配额用白名单 / `Custom` 维度，不要放在 gate 里。

API 启动时框架自动扫描带特性的 Controller 端点（路径取端点路由模板、方法取 `[HttpPost]` 等），并由 `RunVivApi` 自动映射
`GET /_viv/ratelimits` 输出清单（`/_viv/**` 不在网关路由模板里，外网透不出去，仅网关直连服务可取）。网关的
`RateLimitRuleDiscoveryService` 每 30 秒（`VivGateway:RateLimitDiscoveryIntervalSeconds`）拉取所有集群目标的清单，
按来源集群短名盖章（`Service = 短名`、规则名变成 `{短名}-{Name}` 进计数键）后与本地 `Rules` 合并：

- 多个副本（滚动发布新旧版本并存）取清单生成时刻最新的一份（`GeneratedAtUnixMs`）；
- 某个服务拉不到：沿用上次拉到的规则，连续失败超过 `VivGateway:RateLimitDiscoveryStaleSeconds`（默认 300 秒）才丢弃该服务规则；
- 本地 `Rules` 里的同名规则（如 `herta-chat-send-user`）优先，可覆盖阈值或把 `PermitLimit` 改成 0 禁用；
- 控制器级特性会给每个 Action 各生成一条规则，规则名自动拼成 `{Name}-{action小写}`（没给 `Name` 则 `{controller}-{action}-{序号}`）。

### CLI

```csharp
[VivCommand("migrate", "执行数据库迁移")]
public class Cmd_Migrate : AsyncCommand
{
    public override Task<int> ExecuteAsync(CommandContext ctx) { /* ... */ }
}
```

`InputMagic.GetInput(...)` / `Out.PrintlnFormatJson(obj)` 提供交互与格式化输出。

---

## 测试与 CI

- `src/Test/` 每个框架项目一套单测；业务测试项目在各自目录旁（`Viv.Apex.Tests`、`Viv.Herta.Tests`、`Viv.DeepRed.Tests`、`Viv.Mobius.Tests` 等）
- `src/Test/Viv.Fakes/` 是全仓**唯一**允许手写测试替身的地方，各测试项目引用它
- 依赖边界：Apex / Herta 的 Core 与测试只引用 `Viv.SignGate.Proxy`（客户端契约），不要引用 `Viv.SignGate.Core`（服务端实现）
- CI：GitHub Actions [.github/workflows/dotnet.yml](.github/workflows/dotnet.yml) 跑全量测试并上报覆盖率

```bash
dotnet test Viv.slnx
```

---

## 约定与文档

- 更细的架构决策、踩坑记录与硬约定集中在 [CLAUDE.md](CLAUDE.md)：事件契约必须 public setter、群消息读写都校验成员、会话行并发与唯一索引 DDL、投递水位落库、网关短名来源、凭据存放位置等
- 数据库方言差异统一走 `SqlMagic`（表名/列名/分页），手写 SQL 不要写死物理表名
- 新增业务项目：`Core`（实体模型/接口/服务/仓储）+ `Api`（控制器入口）+ 可选 `Worker`（消费者），配置里补一段 `VivOptions`
- 新增需要登录的 provider：账号表与凭据校验留在本域，登录成功后调 `ISignGateClient.MintAsync`；在 SignGate 的 `SignGateOption.Providers` 中登记 provider 与允许调用的 `CallerServices`（对应调用方 `EnvOption.ServiceName`）
