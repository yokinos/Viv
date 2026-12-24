using Viv.Contracts.Abstractions;
using Viv.Entity.Database.Herta;
using Viv.Herta.Core.IRepository;
using Viv.Log;
using Viv.Momo;
using Viv.Momo.Base;

namespace Viv.Herta.Core.Repository
{
    public class GroupNoticeRepository : DataAccessBase, IGroupNoticeRepository
    {
        public GroupNoticeRepository(IVivContext context, IMomoDbContext dbContext, ILoggerContract logger)
            : base(context, dbContext, logger)
        {
        }

        public Task<EtGroupChatNotice?> GetAsync(long realmId, long groupId, long noticeId)
            => _dbContext.SingleOrDefaultAsync<EtGroupChatNotice>(
                x => x.RealmId == realmId && x.GroupChatId == groupId && x.Id == noticeId);

        public Task<List<EtGroupChatNotice>> ListAsync(long realmId, long groupId)
            => _dbContext.FindListAsync<EtGroupChatNotice>(x => x.RealmId == realmId && x.GroupChatId == groupId);

        public async Task AddAsync(EtGroupChatNotice notice)
        {
            if (!await _dbContext.InsertAsync(notice).ConfigureAwait(false))
                throw new InvalidOperationException("群公告写入失败");
        }

        public Task RemoveAsync(long realmId, long groupId, long noticeId)
            => _dbContext.SoftDeleteAsync<EtGroupChatNotice>(
                x => x.RealmId == realmId && x.GroupChatId == groupId && x.Id == noticeId);
    }
}
