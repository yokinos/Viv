using System;
using Viv.Nana.Abstractions;

namespace Viv.EventContracts.Mobius
{
    /// <summary>
    /// 跑一轮对话的跨进程事件：Api 落好用户消息后投出，Worker 消费并跑完这一轮。
    /// </summary>
    public class MobiusTurnEvent : NanaEvent
    {
        public MobiusTurnEvent() { }

        /// <summary>
        /// 会话对外标识（OtConversation.ConversationKey）
        /// </summary>
        public Guid ConversationKey { get; set; }

        /// <summary>
        /// 触发本轮的已落库用户消息（OtMessage.Id）—— 消费端靠它定位"要跑哪一轮"
        /// </summary>
        public long UserMessageId { get; set; }

        /// <summary>
        /// 用户输入正文（与那条用户消息的 Content 一致，省消费端一次读库）
        /// </summary>
        public string Text { get; set; } = string.Empty;
    }
}
