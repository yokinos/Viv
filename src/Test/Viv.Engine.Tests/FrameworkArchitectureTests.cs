using System.Text.RegularExpressions;

namespace Viv.Engine.Tests;

/// <summary>
/// 框架层项目名单与引用方向。阶段 0 只锁「骨架已在、禁边不许出现」；
/// 实现搬家之后这些断言继续有效，目标图收紧时再补新规则。
/// </summary>
public class FrameworkArchitectureTests
{
    private static readonly string[] ExpectedBansheeProjects =
    [
        "Viv.Aoi",
        "Viv.Cli",
        "Viv.Clockwork",
        "Viv.Contracts",
        "Viv.Contracts.Abstractions",
        "Viv.Delusion",
        "Viv.Engine",
        "Viv.Engine.Abstractions",
        "Viv.Engine.Hosting",
        "Viv.Engine.Http",
        "Viv.Engine.Gateway",
        "Viv.Keke",
        "Viv.Keke.Grpc",
        "Viv.Keke.MagicOnion",
        "Viv.Kinna",
        "Viv.Kinna.Abstractions",
        "Viv.Kinna.Hosting",
        "Viv.Kinna.SignalR",
        "Viv.Kinna.WebSockets",
        "Viv.Log",
        "Viv.Momo",
        "Viv.Momo.SqlServer",
        "Viv.Momo.PostgreSQL",
        "Viv.Nana",
        "Viv.Nana.Abstractions",
        "Viv.Nana.RabbitMq",
        "Viv.Nana.Pulsar",
        "Viv.Nana.Mqtt",
        "Viv.Nana.Saga",
        "Viv.Odette",
        "Viv.Redis",
        "Viv.Sandrone",
        "Viv.Skirk",
        "Viv.Skirk.Outbox",
        "Viv.Skirk.Inbox",
        "Viv.Skirk.AsyncTask",
    ];

    private static readonly string[] ExistingTestProjects =
    [
        "Viv.Aoi.Tests",
        "Viv.Delusion.Tests",
        "Viv.Engine.Tests",
        "Viv.Fakes",
        "Viv.Keke.Tests",
        "Viv.Kinna.Tests",
        "Viv.Momo.Tests",
        "Viv.Nana.Tests",
        "Viv.Redis.Tests",
        "Viv.Sandrone.Tests",
        "Viv.SignGate.Tests",
        "Viv.Skirk.Tests",
    ];

    [Fact]
    public void BansheeProjects_MatchPhase0Inventory()
    {
        var actual = Directory.GetDirectories(Path.Combine(RepoRoot, "src", "Banshee"))
            .Select(Path.GetFileName)
            .Where(name => name is not null && File.Exists(Path.Combine(RepoRoot, "src", "Banshee", name, name + ".csproj")))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedBansheeProjects.OrderBy(name => name, StringComparer.Ordinal), actual);
    }

    [Fact]
    public void ExistingTestProjects_AreUnchanged()
    {
        foreach (var name in ExistingTestProjects)
        {
            var csproj = Path.Combine(RepoRoot, "src", "Test", name, name + ".csproj");
            Assert.True(File.Exists(csproj), $"缺少既有测试项目：{name}");
        }

        var extra = Directory.GetDirectories(Path.Combine(RepoRoot, "src", "Test"))
            .Select(Path.GetFileName)
            .Where(name => name is not null
                && name.EndsWith(".Tests", StringComparison.Ordinal)
                && File.Exists(Path.Combine(RepoRoot, "src", "Test", name, name + ".csproj")))
            .Cast<string>()
            .Except(ExistingTestProjects, StringComparer.Ordinal)
            .ToArray();

        Assert.True(extra.Length == 0, "不新增测试项目：" + string.Join(", ", extra));

        Assert.False(
            File.Exists(Path.Combine(RepoRoot, "src", "Test", "Viv.Outbox.Tests", "Viv.Outbox.Tests.csproj")),
            "发件箱 / Inbox 用例已并入 Viv.Skirk.Tests，不应再保留 Viv.Outbox.Tests。");
    }

    [Fact]
    public void Engine_ReferencesLogExplicitly()
    {
        Assert.Contains("Viv.Log", ReferencesOf("Viv.Engine"));
    }

    [Theory]
    [InlineData("Viv.Contracts", "Viv.Contracts.Abstractions")]
    [InlineData("Viv.Engine.Abstractions", "Viv.Contracts")]
    [InlineData("Viv.Engine.Hosting", "Viv.Engine")]
    [InlineData("Viv.Engine.Hosting", "Viv.Engine.Abstractions")]
    [InlineData("Viv.Engine.Hosting", "Viv.Engine.Http")]
    [InlineData("Viv.Engine.Http", "Viv.Engine")]
    [InlineData("Viv.Engine.Gateway", "Viv.Engine.Http")]
    [InlineData("Viv.Engine.Gateway", "Viv.Engine")]
    [InlineData("Viv.Nana", "Viv.Nana.Abstractions")]
    [InlineData("Viv.Nana.RabbitMq", "Viv.Nana.Abstractions")]
    [InlineData("Viv.Nana.Pulsar", "Viv.Nana.Abstractions")]
    [InlineData("Viv.Nana.Saga", "Viv.Nana")]
    [InlineData("Viv.Nana.Saga", "Viv.Momo")]
    [InlineData("Viv.Keke.Grpc", "Viv.Keke")]
    [InlineData("Viv.Keke.MagicOnion", "Viv.Keke")]
    [InlineData("Viv.Momo.SqlServer", "Viv.Momo")]
    [InlineData("Viv.Momo.PostgreSQL", "Viv.Momo")]
    [InlineData("Viv.Kinna", "Viv.Kinna.Abstractions")]
    [InlineData("Viv.Kinna.Hosting", "Viv.Kinna.Abstractions")]
    [InlineData("Viv.Kinna.Hosting", "Viv.Kinna")]
    [InlineData("Viv.Kinna.Hosting", "Viv.Kinna.SignalR")]
    [InlineData("Viv.Kinna.Hosting", "Viv.Kinna.WebSockets")]
    [InlineData("Viv.Kinna.SignalR", "Viv.Kinna.Abstractions")]
    [InlineData("Viv.Kinna.WebSockets", "Viv.Kinna.Abstractions")]
    [InlineData("Viv.Skirk.Outbox", "Viv.Momo")]
    [InlineData("Viv.Skirk.Outbox", "Viv.Nana")]
    [InlineData("Viv.Skirk.Inbox", "Viv.Momo")]
    [InlineData("Viv.Skirk.AsyncTask", "Viv.Momo")]
    [InlineData("Viv.Skirk", "Viv.Skirk.Outbox")]
    [InlineData("Viv.Skirk", "Viv.Skirk.Inbox")]
    [InlineData("Viv.Skirk", "Viv.Skirk.AsyncTask")]
    [InlineData("Viv.Engine", "Viv.Skirk")]
    [InlineData("Viv.Engine", "Viv.Nana.RabbitMq")]
    [InlineData("Viv.Engine", "Viv.Nana.Pulsar")]
    [InlineData("Viv.Engine", "Viv.Nana.Mqtt")]
    [InlineData("Viv.Engine", "Viv.Nana.Saga")]
    [InlineData("Viv.Engine", "Viv.Momo.SqlServer")]
    [InlineData("Viv.Engine", "Viv.Momo.PostgreSQL")]
    [InlineData("Viv.Engine", "Viv.Keke.Grpc")]
    [InlineData("Viv.Engine", "Viv.Keke.MagicOnion")]
    [InlineData("Viv.Engine", "Viv.Kinna.Abstractions")]
    [InlineData("Viv.Engine.Hosting", "Viv.Keke.Grpc")]
    [InlineData("Viv.Engine.Hosting", "Viv.Keke.MagicOnion")]
    [InlineData("Viv.Engine.Hosting", "Viv.Skirk")]
    [InlineData("Viv.Engine.Gateway", "Viv.Engine.Abstractions")]
    public void Skeleton_HasPlannedReference(string project, string dependency)
    {
        Assert.Contains(dependency, ReferencesOf(project));
    }

    [Theory]
    [InlineData("Viv.Kinna", "Viv.Engine")]
    [InlineData("Viv.Kinna", "Viv.Nana")]
    [InlineData("Viv.Kinna", "Viv.Redis")]
    [InlineData("Viv.Kinna", "Viv.Momo")]
    [InlineData("Viv.Nana", "Viv.Engine")]
    [InlineData("Viv.Nana", "Viv.Skirk.Outbox")]
    [InlineData("Viv.Contracts", "Viv.Delusion")]
    [InlineData("Viv.Contracts.Abstractions", "Viv.Contracts")]
    [InlineData("Viv.Contracts.Abstractions", "Viv.Delusion")]
    [InlineData("Viv.Contracts.Abstractions", "Viv.Engine")]
    [InlineData("Viv.Contracts.Abstractions", "Viv.Sandrone")]
    [InlineData("Viv.Skirk.Inbox", "Viv.Skirk.Outbox")]
    [InlineData("Viv.Skirk.AsyncTask", "Viv.Skirk.Outbox")]
    [InlineData("Viv.Skirk.Outbox", "Viv.Skirk")]
    [InlineData("Viv.Skirk.Inbox", "Viv.Skirk")]
    [InlineData("Viv.Skirk.AsyncTask", "Viv.Skirk")]
    [InlineData("Viv.Nana", "Viv.Skirk")]
    [InlineData("Viv.Nana", "Viv.Skirk.Inbox")]
    [InlineData("Viv.Nana", "Viv.Skirk.AsyncTask")]
    [InlineData("Viv.Contracts", "Viv.Engine")]
    [InlineData("Viv.Contracts", "Viv.Momo")]
    [InlineData("Viv.Contracts", "Viv.Nana")]
    [InlineData("Viv.Contracts", "Viv.Redis")]
    [InlineData("Viv.Contracts", "Viv.Log")]
    [InlineData("Viv.Engine.Hosting", "Viv.Engine.Gateway")]
    [InlineData("Viv.Engine.Gateway", "Viv.Engine.Hosting")]
    [InlineData("Viv.Engine.Abstractions", "Viv.Engine")]
    [InlineData("Viv.Skirk.Inbox", "Viv.Nana")]
    [InlineData("Viv.Skirk.AsyncTask", "Viv.Nana")]
    [InlineData("Viv.Nana.Mqtt", "Viv.Nana")]
    [InlineData("Viv.Engine.Gateway", "Viv.Momo")]
    [InlineData("Viv.Engine.Gateway", "Viv.Nana")]
    [InlineData("Viv.Nana", "Viv.Nana.RabbitMq")]
    [InlineData("Viv.Nana", "Viv.Nana.Pulsar")]
    [InlineData("Viv.Nana.RabbitMq", "Viv.Nana")]
    [InlineData("Viv.Nana.Pulsar", "Viv.Nana")]
    [InlineData("Viv.Nana.Abstractions", "Viv.Nana")]
    [InlineData("Viv.Nana.Abstractions", "Viv.Nana.RabbitMq")]
    [InlineData("Viv.Nana.Abstractions", "Viv.Nana.Pulsar")]
    [InlineData("Viv.Nana", "Viv.Nana.Mqtt")]
    [InlineData("Viv.Nana", "Viv.Nana.Saga")]
    [InlineData("Viv.Engine.Abstractions", "Viv.Sandrone")]
    [InlineData("Viv.Engine.Hosting", "Viv.Sandrone")]
    [InlineData("Viv.Nana", "Viv.Momo")]
    [InlineData("Viv.Keke", "Viv.Keke.Grpc")]
    [InlineData("Viv.Keke", "Viv.Keke.MagicOnion")]
    [InlineData("Viv.Momo", "Viv.Momo.SqlServer")]
    [InlineData("Viv.Momo", "Viv.Momo.PostgreSQL")]
    [InlineData("Viv.Kinna", "Viv.Kinna.WebSockets")]
    [InlineData("Viv.Kinna", "Viv.Kinna.SignalR")]
    [InlineData("Viv.Kinna", "Viv.Kinna.Hosting")]
    [InlineData("Viv.Kinna.Abstractions", "Viv.Kinna.Hosting")]
    [InlineData("Viv.Kinna.SignalR", "Viv.Kinna.Hosting")]
    [InlineData("Viv.Kinna.WebSockets", "Viv.Kinna.Hosting")]
    [InlineData("Viv.Engine", "Viv.Kinna")]
    [InlineData("Viv.Engine", "Viv.Kinna.SignalR")]
    [InlineData("Viv.Engine", "Viv.Kinna.WebSockets")]
    [InlineData("Viv.Engine", "Viv.Kinna.Hosting")]
    [InlineData("Viv.Kinna.Abstractions", "Viv.Kinna")]
    [InlineData("Viv.Kinna.Abstractions", "Viv.Kinna.SignalR")]
    [InlineData("Viv.Kinna.Abstractions", "Viv.Kinna.WebSockets")]
    [InlineData("Viv.Kinna.SignalR", "Viv.Kinna")]
    [InlineData("Viv.Kinna.SignalR", "Viv.Kinna.WebSockets")]
    [InlineData("Viv.Kinna.WebSockets", "Viv.Kinna")]
    [InlineData("Viv.Kinna.WebSockets", "Viv.Kinna.SignalR")]
    public void ForbiddenReference_IsAbsent(string project, string dependency)
    {
        Assert.DoesNotContain(dependency, ReferencesOf(project));
    }

    [Fact]
    public void BansheeGraph_HasNoCycle()
    {
        var graph = ExpectedBansheeProjects.ToDictionary(name => name, ReferencesOf, StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var stack = new List<string>();

        foreach (var project in ExpectedBansheeProjects)
        {
            Visit(project);
        }

        void Visit(string project)
        {
            if (visited.Contains(project)) return;
            if (!visiting.Add(project))
            {
                var start = stack.IndexOf(project);
                var cycle = string.Join(" → ", stack.Skip(start).Append(project));
                Assert.Fail("框架项目出现循环引用：" + cycle);
            }

            stack.Add(project);
            if (graph.TryGetValue(project, out var refs))
            {
                foreach (var dependency in refs.Where(graph.ContainsKey))
                {
                    Visit(dependency);
                }
            }

            stack.RemoveAt(stack.Count - 1);
            visiting.Remove(project);
            visited.Add(project);
        }
    }

    [Fact]
    public void Slnx_ListsEveryBansheeProject()
    {
        var slnx = File.ReadAllText(Path.Combine(RepoRoot, "Viv.slnx"));
        foreach (var name in ExpectedBansheeProjects)
        {
            Assert.Contains($"src/Banshee/{name}/{name}.csproj", slnx);
        }
    }

    [Fact]
    public void Keke_DoesNotUseAspNetCoreSharedFramework()
    {
        var csproj = File.ReadAllText(Path.Combine(RepoRoot, "src", "Banshee", "Viv.Keke", "Viv.Keke.csproj"));
        Assert.DoesNotContain("Microsoft.AspNetCore.App", csproj);
    }

    private static string RepoRoot { get; } = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Viv.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("从测试输出目录向上找不到 Viv.slnx。");
    }

    private static HashSet<string> ReferencesOf(string project)
    {
        var csproj = Path.Combine(RepoRoot, "src", "Banshee", project, project + ".csproj");
        Assert.True(File.Exists(csproj), "缺少项目文件：" + csproj);

        var text = File.ReadAllText(csproj);
        var refs = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(text, @"ProjectReference\s+Include=""([^""]+)"""))
        {
            var relative = match.Groups[1].Value.Replace('\\', '/');
            var name = Path.GetFileNameWithoutExtension(relative);
            if (!string.IsNullOrEmpty(name))
            {
                refs.Add(name);
            }
        }

        return refs;
    }
}
