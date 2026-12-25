using Viv.EventContracts.Herta;
using Viv.Herta.Link.Hubs;
using Viv.Kinna.Dispatch;
using Viv.Nana;
using Viv.Nana.Abstractions;

namespace Viv.Herta.Link.Consumers
{
    /// <summary>
    /// 聊天消息推送。共享订阅：每条事件只被一个副本消费，再由分发器查路由目录定向投递
    /// （用户在哪个实例就发到哪个实例；目录查不到按 Skipped 处理）。
    /// </summary>
    [NanaConsumer]
    public class SendMessageConsumer : VivConsumer<SendMessageEvent>
    {
        private readonly IKinnaMessageDispatcher<ChatHub, SendMessageEvent> _dispatcher;

        public SendMessageConsumer(VivConsumerDependency dependency, IKinnaMessageDispatcher<ChatHub, SendMessageEvent> dispatcher)
            : base(dependency)
        {
            _dispatcher = dispatcher;
        }

        protected override object? GetConsumeLockKey(NanaEnvelope<SendMessageEvent> envelope) => null;

        /// <inheritdoc />
        public override async Task<SubscribeResult> ReceiveMessageAsync(NanaEnvelope<SendMessageEvent> envelope, CancellationToken cancellationToken = default)
        {
            var evt = envelope.Content;
            if (evt == null)
                return SubscribeResult.Failed(false, "Message content is null");

            var context = envelope.Context is { } content
                ? KinnaPushContext.From(content, envelope.MessageId)
                : null;

            var outcome = await _dispatcher.DispatchAsync(evt, context, cancellationToken).ConfigureAwait(false);

            // Skipped 是目标不在本机；失败也不回队，缺口由客户端补拉
            return outcome is KinnaPushOutcome.Success or KinnaPushOutcome.Skipped
                ? SubscribeResult.Success()
                : SubscribeResult.Failed(false, "推送失败");
        }
    }
}
