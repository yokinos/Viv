using Microsoft.AspNetCore.SignalR;
using Viv.Kinna.Ports;

namespace Viv.Fakes;

/// <summary>路由目录替身：内存字典 + 调用记录。</summary>
public sealed class RecordingKinnaRouteDirectory<THub> : IKinnaRouteDirectory<THub> where THub : Hub
{
    public Dictionary<string, string> Owners { get; } = new(StringComparer.Ordinal);

    public List<(string Key, string InstanceId, TimeSpan Ttl)> Sets { get; } = new();

    /// <summary>续期尝试记录：true=成功（条目缺失或就是自己），false=已被其它实例接管</summary>
    public List<(string Key, string InstanceId, bool Renewed)> Renews { get; } = new();

    public List<(string Key, string InstanceId)> Removes { get; } = new();

    public Exception? ThrowOnSet { get; set; }

    public Exception? ThrowOnGet { get; set; }

    public Task SetOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        Sets.Add((userKey, instanceId, ttl));
        if (ThrowOnSet != null) throw ThrowOnSet;

        Owners[userKey] = instanceId;
        return Task.CompletedTask;
    }

    public Task<bool> RenewOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        if (ThrowOnSet != null) throw ThrowOnSet;

        // 与真实实现一致：条目不存在或就是自己才写；被别的实例接管时不能抢回来
        var canRenew = !Owners.TryGetValue(userKey, out var current) || current == instanceId;
        if (canRenew)
        {
            Owners[userKey] = instanceId;
        }

        Renews.Add((userKey, instanceId, canRenew));
        return Task.FromResult(canRenew);
    }

    public Task<string?> GetOwnerAsync(string userKey, CancellationToken cancellationToken = default)
    {
        if (ThrowOnGet != null) throw ThrowOnGet;

        return Task.FromResult(Owners.TryGetValue(userKey, out var owner) ? owner : null);
    }

    public Task RemoveOwnerAsync(string userKey, string instanceId, CancellationToken cancellationToken = default)
    {
        Removes.Add((userKey, instanceId));
        if (Owners.TryGetValue(userKey, out var current) && current == instanceId)
        {
            Owners.Remove(userKey);
        }

        return Task.CompletedTask;
    }
}

/// <summary>跨副本推送通道替身：记录单播与广播。</summary>
public sealed class RecordingKinnaRouteBus<THub> : IKinnaRouteBus<THub> where THub : Hub
{
    public string InstanceId { get; set; } = "self";

    public List<(string InstanceId, KinnaRouteCommand Command)> SentToInstance { get; } = new();

    public List<KinnaRouteCommand> Broadcast { get; } = new();

    public Exception? ThrowOnPublish { get; set; }

    public Task PublishToInstanceAsync(string instanceId, KinnaRouteCommand command, CancellationToken cancellationToken = default)
    {
        if (ThrowOnPublish != null) throw ThrowOnPublish;

        SentToInstance.Add((instanceId, command));
        return Task.CompletedTask;
    }

    public Task PublishToAllAsync(KinnaRouteCommand command, CancellationToken cancellationToken = default)
    {
        if (ThrowOnPublish != null) throw ThrowOnPublish;

        Broadcast.Add(command);
        return Task.CompletedTask;
    }

    public IDisposable Subscribe(Func<KinnaRouteCommand, Task> handler) => NoopDisposable.Instance;

    private sealed class NoopDisposable : IDisposable
    {
        public static readonly NoopDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}
