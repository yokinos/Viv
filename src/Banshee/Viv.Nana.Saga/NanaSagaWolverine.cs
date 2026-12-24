using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Persistence;

namespace Viv.Nana.Saga
{
    /// <summary>把 EF Saga 持久化挂进 Wolverine。由 Engine 在 AddVivWolverine 回调里调用。</summary>
    public static class NanaSagaWolverine
    {
        public static void Configure(WolverineOptions opts, IReadOnlyList<Type> sagaTypes)
        {
            // Lightweight = 无 durable outbox：saga 状态变更直接走 DbContext 事务，
            // 不要求数据库消息持久化（Eager 默认会要求，导致 "not using Database backed message persistence"）。
            opts.UseEntityFrameworkCoreTransactions(TransactionMiddlewareMode.Lightweight);
            foreach (var sagaType in sagaTypes)
                opts.Discovery.IncludeType(sagaType);
        }
    }
}
