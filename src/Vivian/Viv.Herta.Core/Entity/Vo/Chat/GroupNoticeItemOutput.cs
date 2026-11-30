namespace Viv.Herta.Core.Entity.Vo.Chat
{
    public class GroupNoticeItemOutput
    {
        public long NoticeId { get; set; }

        public long PublisherUserId { get; set; }

        public string? Title { get; set; }

        public string? Content { get; set; }

        public bool IsTop { get; set; }

        public DateTime StartAt { get; set; }

        public DateTime? EndAt { get; set; }
    }
}
