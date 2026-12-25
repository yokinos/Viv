using System.Text;
using Microsoft.Extensions.Configuration;
using Viv.Engine;
using Viv.Keke;
using Viv.Momo.Options;
using Viv.Nana.Abstractions.Options;

namespace Viv.Engine.Tests;

/// <summary>
/// VivConfigLoader.Load(IConfiguration) 从 appsettings.json 的 VivOptions 节点绑定。
/// 验证 MS ConfigurationBinder 语义：枚举("0")/数值/bool/数组/BaseType 字符串/null 节点跳过，
/// JSON 形状对齐真实服务配置（含 EntityTypeOptions.BaseType 程序集限定名）。
/// 与 RequestTokenResolverTests 共享禁用并行集合（都改静态 VivEngine.VivOptions）。
/// </summary>
[Collection("VivEngineStaticState")]
public class VivConfigBindingTests
{
    private const string Json = /* lang=json */
        """
        {
          "VivOptions": {
            "EnvOption": { "InternalToken": "tok-abc", "Env": 0, "ServiceName": "viv.apex.api", "MachineId": 101 },
            "DIOptions": [
              { "AssemblyName": "Viv.Apex.Core", "Namespace": "Viv.Apex.Core.Service", "BaseType": null, "ClassNameEndsWith": "Service", "ClassNameStartsWith": "" },
              { "AssemblyName": "Viv.Apex.Core", "Namespace": "Viv.Apex.Core.Repository", "BaseType": null, "ClassNameEndsWith": "Repository", "ClassNameStartsWith": "" }
            ],
            "CacheOption": { "CacheProviderType": 1, "RedisOptions": { "RedisMode": 0, "ConnectionString": "x", "SentinelEndPoints": [], "MaxDbIndex": 12 }, "IsEnableMemoryCache": true },
            "LogOption": { "LogType": 1, "IsUseSeq": true, "SeqUrl": "https://seq", "SeqApiKey": "k" },
            "DatabaseOption": {
              "DatabaseSource": 0,
              "MasterConnectionString": "server=x;database=viv_test",
              "SlaveConnectionStrings": [],
              "Timeout": 30,
              "SlowQueryThresholdMs": 1500,
              "EntityTypeOptions": [
                {
                  "AssemblyName": "Viv.Entity",
                  "Namespace": "Viv.Entity.Database.Apex",
                  "BaseType": "Viv.Momo.Interface.IEntity, Viv.Momo, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
                  "ClassNameEndsWith": "",
                  "ClassNameStartsWith": ""
                }
              ]
            },
            "NanaOption": {
              "Provider": "Pulsar",
              "RabbitMq": { "Host": "h", "Port": 5672, "UserName": "u", "Password": "p", "VirtualHost": "v" },
              "Pulsar": {
                "ServiceUrl": "pulsar://p:6650",
                "AdminUrl": "http://p:8080",
                "Tenant": "t1",
                "Namespace": "ns1",
                "AuthToken": "tok",
                "Routes": [ { "AppId": 7, "Tenant": "t2", "Namespace": "ns2" } ]
              },
              "RetryCount": 3, "ConsumerTypes": [], "SagaDatabaseSource": 0, "SagaConnectionString": "s"
            },
            "OutboxOption": { "EnableDispatcher": true, "PollIntervalSeconds": 7, "BatchSize": 50, "MaxRetryCount": 4, "LeaseSeconds": 30, "AutoCreateTable": false, "RetentionDays": 3 },
            "TokenOption": null,
            "TickOption": null,
            "KekeOption": { "EnableHttp": true, "GrpcOption": null },
            "S3Option": null
          }
        }
        """;

    [Fact]
    public void 从VivOptions节点绑定VivOptions()
    {
        var config = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(Json)))
            .Build();

        var options = VivConfigLoader.Load(config);

        // EnvOption
        Assert.Equal("tok-abc", options.EnvOption!.InternalToken);
        Assert.Equal("viv.apex.api", options.EnvOption.ServiceName);
        Assert.Equal(101, options.EnvOption.MachineId);
        Assert.Equal(0, (int)options.EnvOption.Env);

        // DIOptions（数组：多条扫描规则取并集）
        Assert.Equal(2, options.DIOptions!.Count);
        Assert.Equal("Viv.Apex.Core.Service", options.DIOptions[0].Namespace);
        Assert.Equal("Service", options.DIOptions[0].ClassNameEndsWith);
        Assert.Equal("Viv.Apex.Core.Repository", options.DIOptions[1].Namespace);
        Assert.Equal("Repository", options.DIOptions[1].ClassNameEndsWith);

        // JSON null 节点应保持 null（不实例化默认对象）
        Assert.Null(options.TokenOption);
        Assert.Null(options.TickOption);
        Assert.Null(options.S3Option);

        // CacheOption（枚举 + 嵌套 + bool + 空数组）
        Assert.Equal(1, (int)options.CacheOption!.CacheProviderType);
        Assert.Equal("x", options.CacheOption.RedisOptions!.ConnectionString);
        Assert.Empty(options.CacheOption.RedisOptions.SentinelEndPoints);
        Assert.Equal(12, options.CacheOption.RedisOptions.MaxDbIndex);
        Assert.True(options.CacheOption.IsEnableMemoryCache);

        // DatabaseOption（数组 + BaseType 字符串绑定，扫描时由 TypeScanMagic 解析）
        Assert.Equal(0, (int)options.DatabaseOption!.DatabaseSource);
        Assert.Equal("server=x;database=viv_test", options.DatabaseOption.MasterConnectionString);
        Assert.Empty(options.DatabaseOption.SlaveConnectionStrings);
        var entity = Assert.Single(options.DatabaseOption.EntityTypeOptions);
        Assert.Equal("Viv.Entity", entity.AssemblyName);
        Assert.Equal("Viv.Entity.Database.Apex", entity.Namespace);
        Assert.Equal("Viv.Momo.Interface.IEntity, Viv.Momo, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null", entity.BaseType);
        Assert.Equal(typeof(Viv.Momo.Interface.IEntity), Type.GetType(entity.BaseType!));

        // NanaOption（Provider 枚举按名字绑定 + RabbitMq/Pulsar 子节 + 数组）
        Assert.Equal(MqProvider.Pulsar, options.NanaOption!.Provider);
        Assert.Equal(5672, options.NanaOption.RabbitMq.Port);
        Assert.Equal("u", options.NanaOption.RabbitMq.UserName);
        Assert.Equal("pulsar://p:6650", options.NanaOption.Pulsar.ServiceUrl);
        Assert.Equal("http://p:8080", options.NanaOption.Pulsar.AdminUrl);
        Assert.Equal("t1", options.NanaOption.Pulsar.Tenant);
        Assert.Equal("ns1", options.NanaOption.Pulsar.Namespace);
        Assert.Equal("tok", options.NanaOption.Pulsar.AuthToken);
        Assert.Null(options.NanaOption.Pulsar.TenantRouter);
        var route = Assert.Single(options.NanaOption.Pulsar.Routes);
        Assert.Equal(7, route.AppId);
        Assert.Null(route.SubjectId);
        Assert.Equal("t2", route.Tenant);
        Assert.Equal("ns2", route.Namespace);
        Assert.Empty(options.NanaOption.ConsumerTypes);

        // OutboxOption（发件箱：数值 / bool）
        Assert.True(options.OutboxOption!.EnableDispatcher);
        Assert.Equal(7, options.OutboxOption.PollIntervalSeconds);
        Assert.Equal(50, options.OutboxOption.BatchSize);
        Assert.Equal(4, options.OutboxOption.MaxRetryCount);
        Assert.Equal(30, options.OutboxOption.LeaseSeconds);
        Assert.False(options.OutboxOption.AutoCreateTable);
        Assert.Equal(3, options.OutboxOption.RetentionDays);

        // KekeOption（null 子节点）
        Assert.True(options.KekeOption!.EnableHttp);
        Assert.Null(options.KekeOption.GrpcOption);
    }

    /// <summary>
    /// appsettings 里 Provider 写的是品牌大小写 "RabbitMQ"，枚举成员是 RabbitMq —— 配置绑定按名字不区分大小写。
    /// </summary>
    [Fact]
    public void NanaOption_Provider按名字绑定不区分大小写()
    {
        const string json = """
        { "VivOptions": { "NanaOption": { "Provider": "RabbitMQ", "RabbitMq": { "Host": "h" } } } }
        """;
        var config = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var options = VivConfigLoader.Load(config);

        Assert.Equal(MqProvider.RabbitMq, options.NanaOption!.Provider);
        Assert.Equal("h", options.NanaOption.RabbitMq.Host);
    }

    /// <summary>
    /// 慢查询阈值是可选的：节点里没写就用默认值，不用每个服务的 appsettings.json 都补一行
    /// </summary>
    [Fact]
    public void 慢查询阈值默认1000毫秒()
    {
        Assert.Equal(1000, new DatabaseOptions().SlowQueryThresholdMs);
    }

    /// <summary>
    /// GrpcOption 只有 Protocol + Port 两个键（EnableServer 已移除），Protocol 支持按名字绑定。
    /// Serves* 是纯派生量，跟着 Protocol 走。
    /// </summary>
    [Theory]
    [InlineData("None")]
    [InlineData("Grpc")]
    [InlineData("MagicOnion")]
    [InlineData("Both")]
    public void GrpcOption协议按名字绑定(string protocol)
    {
        var config = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes($$"""
                { "VivOptions": { "KekeOption": { "EnableHttp": false, "GrpcOption": { "Protocol": "{{protocol}}", "Port": 7100 } } } }
                """)))
            .Build();

        var grpc = VivConfigLoader.Load(config).KekeOption!.GrpcOption!;
        var expected = Enum.Parse<KekeProtocol>(protocol);

        Assert.Equal(expected, grpc.Protocol);
        Assert.Equal(7100, grpc.Port);
        Assert.Equal(expected.HasFlag(KekeProtocol.Grpc), grpc.ServesGrpc);
        Assert.Equal(expected.HasFlag(KekeProtocol.MagicOnion), grpc.ServesMagicOnion);
    }
}
