using Serilog.Context;
using Viv.Contracts;

namespace Viv.Log
{
    /// <summary>
    /// 把 traceId 接回当前异步流：同时写入 <see cref="VivCallContext"/> 与 Serilog 的 <c>LogContext</c>，
    /// Dispose 时还原成进入前的值（外层可能本来就在某个请求的异步流里）。
    ///
    /// <para>给 HTTP 管道之外的入口用：MQ 消费（信封 <c>Context.TraceId</c>）、
    /// Outbox 投递（<c>TraceId</c>）、Skirk 后台任务（任务行 <c>TraceId</c>）。
    /// HTTP 请求入口不用它 —— <c>RequestTrackMiddleware</c> 自己已经把两处都设好了。</para>
    /// </summary>
    public static class VivTraceScope
    {
        /// <summary>属性名与 <c>RequestTrackMiddleware</c> 推入的一致，模板里是同一个 <c>{TraceId}</c></summary>
        private const string TraceIdProperty = "TraceId";

        private static readonly IDisposable NoopScope = new NoopDisposable();

        /// <summary>
        /// 进入一个带着 traceId 的作用域。traceId 为空时返回空作用域，不动现有上下文。
        /// </summary>
        public static IDisposable Begin(string? traceId)
        {
            if (string.IsNullOrWhiteSpace(traceId))
            {
                return NoopScope;
            }

            var previous = VivCallContext.TraceId;
            VivCallContext.TraceId = traceId;
            var logScope = LogContext.PushProperty(TraceIdProperty, traceId);
            return new Scope(previous, logScope);
        }

        private sealed class Scope : IDisposable
        {
            private readonly string? _previous;
            private readonly IDisposable _logScope;

            public Scope(string? previous, IDisposable logScope)
            {
                _previous = previous;
                _logScope = logScope;
            }

            public void Dispose()
            {
                _logScope.Dispose();
                // 只还原 traceId；holderId 归调用方（VivConsumer 的 finally 等）自己管
                VivCallContext.TraceId = _previous;
            }
        }

        private sealed class NoopDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
