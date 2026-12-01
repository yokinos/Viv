namespace Viv.Apex.Core.IRepository
{
    /// <summary>
    /// 丢掉用户授权快照。角色授权、角色启停、用户挂的角色变了之后必须调，
    /// 否则判定还会用旧掩码，直到缓存自己过期。
    /// </summary>
    public interface IUserGrantCache
    {
        Task InvalidateUserAsync(long userId);
    }
}
