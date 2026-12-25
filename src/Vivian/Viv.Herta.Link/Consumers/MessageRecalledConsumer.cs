using Viv.EventContracts.Herta;
using Viv.Herta.Link.Hubs;
using Viv.Kinna.Dispatch;
using Viv.Nana;
using Viv.Nana.Abstractions;

namespace Viv.Herta.Link.Consumers
{
    /// <summary>
    /// 撤回通知推送，与发送消息一致：共享订阅 + 分发器按路由目录定向投递，
    /// 不再每个副本各消费一遍。
    /// </summary>
    [NanaConsumer]
    public class MessageRecalledConsumer : VivConsumer<MessageRecalledEvent>
    {
        private readonly IKinnaMessageDispatcher<ChatHub, MessageRecalledEvent> _dispatcher;

        public MessageRecalledConsumer(VivConsumerDependency dependency, IKinnaMessageDispatcher<ChatHub, MessageRecalledEvent> dispatcher)
            : base(dependency)
        {
            _dispatcher = dispatcher;
        }

        protected override object? GetConsumeLockKey(NanaEnvelope<MessageRecalledEvent> envelope) => null;

        public override async Task<SubscribeResult> ReceiveMessageAsync(
            NanaEnvelope<MessageRecalledEvent> envelope,
            CancellationToken cancellationToken = default)
        {
            var evt = envelope.Content;
            if (evt == null)
                return SubscribeResult.Failed(false, "Message content is null");

            var context = envelope.Context is { } content
                ? KinnaPushContext.From(content, envelope.MessageId)
                : null;

            var outcome = await _dispatcher.DispatchAsync(evt, context, cancellationToken).ConfigureAwait(false);

            return outcome is KinnaPushOutcome.Success or KinnaPushOutcome.Skipped
                ? SubscribeResult.Success()
                : SubscribeResult.Failed(false, "推送失败");
        }
    }
}
