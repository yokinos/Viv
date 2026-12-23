# viv-api 模板

`dotnet new viv-api` 的模板目录（无代码依赖，只用 `.template.config/` 描述）。

## 安装 / 卸载

```bash
dotnet new install ./templates/viv-api
dotnet new list viv-api
dotnet new uninstall ./templates/viv-api
```

## 生成

```bash
dotnet new viv-api -n Viv.Billing -o src/Vivian/Viv.Billing.Api \
  --service-name viv.billing.api --short-name billing --display-name "Viv Billing API" \
  --machine-id 30 --port 5081 --include-elysia true
```

- `-n` 传**根名**（如 `Viv.Billing`），模板内 `Viv.Template` 会替换成它：产出 `Viv.Billing.Api.csproj`、命名空间 `Viv.Billing.Api`、Core 引用 `..\Viv.Billing.Core\Viv.Billing.Core.csproj`。
- `-o` 是落盘目录，按仓库约定放 `src/Vivian/Viv.<名>.Api`。
- `--include-elysia` 打开时生成 `AddVivApiGates()` + `AddVivApi(mvc => mvc.Filters.AddElysiaFilter())`，否则是 `AddVivApi()`。

## 生成后仍要手工做的几件事（模板改不到工程外）

1. `Viv.slnx` 里加这个工程。
2. `Viv.Aspire.AppHost.csproj` 加对 Api 工程的 `ProjectReference`；`AppHost.cs` 里
   `builder.AddProject<Projects.Viv_Billing_Api>("viv-billing-api")`，并在网关链上 `.WithReference(...)`。
3. 需要被其他服务调用（下游代理）时，另建 `Viv.<名>.Proxy` 实现 `IVivRpcProxyModule`。
4. 需要数据库 / Redis / MQ / Token 等模块时，在 `appsettings.json` 的 `VivOptions` 节点补对应 `*Option` 配置段（`CacheOption`、`DatabaseOption`、`NanaOption`、`TokenOption`、`KekeOption`…）。
5. `appsettings.Development.json` 被 `.gitignore` 忽略，本地自建。
