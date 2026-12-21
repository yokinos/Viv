using Microsoft.AspNetCore.SignalR;

namespace Viv.Kinna.Ports
{
    /// <summary>
    /// 用户 → 实例 的路由目录。只当索引，不是事实源：连接是否真的在本机以 <c>IKinnaConnectionPool</c> 为准，
    /// 目录查不到/过期只影响定向推送命中率（客户端靠 <c>Resync</c> 补拉），不参与准入。
    ///
    /// <para>框架不引 Redis：实现留在宿主（Herta 用 Redis 字符串 + TTL）。
    /// 登记由连接所属实例写、心跳续期、最后一个连接离开时条件删除；实例崩溃靠 TTL 过期。
    /// 复用 <see cref="IKinnaKickBus{THub}"/> 的取舍：Redis 抖动不能变成「连不上」，所以这里的失败只记日志、
    /// 不打断登记。</para>
    ///
    /// <para>所有权的三条规则：登记（<see cref="SetOwnerAsync"/>）是覆盖写 —— 新连接总是接管；
    /// 续期（<see cref="RenewOwnerAsync"/>）和释放（<see cref="RemoveOwnerAsync"/>）都必须按当前值条件执行 ——
    /// 旧实例不能把已经被新实例接管的用户抢回来，也不能把新实例的目录项删掉。</para>
    /// </summary>
    public interface IKinnaRouteDirectory<THub> where THub : Hub
    {
        /// <summary>登记（或接管）某个用户的所属实例，带过期时间（覆盖写）</summary>
        Task SetOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default);

        /// <summary>
        /// 续期：仅当目录仍指向 <paramref name="instanceId"/>（或条目已过期不存在）时续期/重建，
        /// 绝不覆盖其它实例的登记。返回 false 表示目录当前属于别的实例（本机这条连接已过时）。
        /// </summary>
        Task<bool> RenewOwnerAsync(string userKey, string instanceId, TimeSpan ttl, CancellationToken cancellationToken = default);

        /// <summary>查某个用户当前所属实例；没人登记/已过期返回 null</summary>
        Task<string?> GetOwnerAsync(string userKey, CancellationToken cancellationToken = default);

        /// <summary>
        /// 释放：仅当值仍是 <paramref name="instanceId"/> 时才删，避免把刚迁到别处的用户目录删掉。
        /// 比对与删除必须是原子的。
        /// </summary>
        Task RemoveOwnerAsync(string userKey, string instanceId, CancellationToken cancellationToken = default);
    }
}
