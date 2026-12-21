using Viv.Contracts;
using Viv.Log;

namespace Viv.Engine.Tests;

/// <summary>
/// VivTraceScope —— HTTP 管道外的入口把 traceId 接回异步流，Dispose 时还原，不污染外层。
/// </summary>
public class VivTraceScopeTests
{
    [Fact]
    public void 进入后写入traceId_退出后还原为原值()
    {
        VivCallContext.TraceId = "outer";

        using (VivTraceScope.Begin("inner"))
        {
            Assert.Equal("inner", VivCallContext.TraceId);
        }

        Assert.Equal("outer", VivCallContext.TraceId);
        VivCallContext.Clear();
    }

    [Fact]
    public void traceId为空_不改动现有上下文()
    {
        VivCallContext.TraceId = "outer";

        using (VivTraceScope.Begin(null))
        {
            Assert.Equal("outer", VivCallContext.TraceId);
        }

        Assert.Equal("outer", VivCallContext.TraceId);
        VivCallContext.Clear();
    }
}
