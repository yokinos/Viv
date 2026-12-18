using StackExchange.Redis;
using System;
using System.Threading.Tasks;
using Viv.Contracts;
using Viv.Contracts.Exceptions;
using Viv.Delusion.Extension;

#nullable disable warnings
#nullable enable annotations
namespace Viv.Redis
{
    public partial class RedisService
    {
        #region 分布式锁（带自动续期）

        /// <summary>
        /// 获取可重入分布式锁（同步，无续期，建议使用异步版本）
        /// </summary>
        public bool AcquireLock(string lockKey, TimeSpan expire, string lockHolderId = null, bool isReentrant = false)
        {
            if (lockHolderId.IsNullOrEmpty())
                lockHolderId = VivCallContext.HolderId;

            if (string.IsNullOrWhiteSpace(lockHolderId) || expire <= TimeSpan.Zero)
                return false;

            // 同步锁不支持续期（续期需要后台线程，同步场景易死锁）
            // 取锁失败统一返回 false，由调用方通过 IsLockHeldAsync 二次裁决（真竞争 vs 服务故障）
            return ExecuteRedis(lockKey, db =>
            {
                if (!isReentrant)
                {
                    return db.StringSet(lockKey, lockHolderId, expire, When.NotExists);
                }

                var scriptResult = db.ScriptEvaluate(RedisLockScripts.ReentrantAcquire, [lockKey], [lockHolderId, (int)expire.TotalSeconds]);
                return (long)scriptResult == 1;
            });
        }

        /// <summary>
        /// 【异步】获取可重入分布式锁（带自动续期）
        /// </summary>
        public async Task<bool> AcquireLockAsync(string lockKey, TimeSpan expire, string lockHolderId = null, bool isReentrant = false)
        {
            if (lockHolderId.IsNullOrEmpty())
                lockHolderId = VivCallContext.HolderId;

            if (string.IsNullOrWhiteSpace(lockHolderId) || expire <= TimeSpan.Zero)
                return false;

            var success = await ExecuteRedisAsync(lockKey, async db =>
            {
                if (!isReentrant)
                {
                    return await db.StringSetAsync(lockKey, lockHolderId, expire, When.NotExists).ConfigureAwait(false);
                }

                var scriptResult = await db.ScriptEvaluateAsync(RedisLockScripts.ReentrantAcquire, [lockKey], [lockHolderId, (int)expire.TotalSeconds]).ConfigureAwait(false);
                return (long)scriptResult == 1;
            }).ConfigureAwait(false);

            if (success)
            {
                LockAutoRenewal.Start(lockKey, lockHolderId, expire, () => TryRenewAsync(lockKey, lockHolderId, expire));
            }

            return success;
        }

        /// <summary>
        /// 查询锁当前是否被持有（取锁失败后用于区分「真竞争」与「服务瞬时不稳/故障」）
        /// </summary>
        /// <param name="lockKey">锁的唯一标识</param>
        /// <returns>
        /// <c>true</c> = 锁确实被其他持有者占用（真竞争）；
        /// <c>false</c> = 锁未被持有（说明刚才取锁失败是瞬时不稳/命令异常）
        /// </returns>
        /// <exception cref="DistributedLockException">Redis 不可用、无法确认锁状态时抛出</exception>
        public async Task<bool> IsLockHeldAsync(string lockKey)
        {
            try
            {
                return await ExecuteRedisAsync(lockKey, async db => await db.KeyExistsAsync(lockKey).ConfigureAwait(false)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new DistributedLockException(lockKey, 0, ex);
            }
        }

        /// <summary>
        /// 释放可重入分布式锁（同步）
        /// </summary>
        public bool ReleaseLock(string lockKey, string lockHolderId = null, bool isReentrant = false)
        {
            if (lockHolderId.IsNullOrEmpty())
                lockHolderId = VivCallContext.HolderId;

            if (string.IsNullOrWhiteSpace(lockHolderId))
                return false;

            return ExecuteRedis(lockKey, db =>
            {
                if (!isReentrant)
                {
                    var normalReleaseScript = @"
                        if redis.call('GET', KEYS[1]) == ARGV[1] then
                            redis.call('DEL', KEYS[1])
                            return 1
                        else
                            return 0
                        end";

                    var result = db.ScriptEvaluate(normalReleaseScript, [lockKey], [lockHolderId]);
                    var released = (long)result == 1;
                    // 非重入：释放即完全释放，停续期（带上持有者，避免误停刚拿到锁的新持有者的续期）
                    if (released)
                        LockAutoRenewal.Stop(lockKey, lockHolderId);
                    return released;
                }

                var scriptResult = db.ScriptEvaluate(RedisLockScripts.ReentrantRelease, [lockKey], [lockHolderId]);
                var code = (long)scriptResult;
                // 仅完全释放（count 1→0，DEL）才停续期；仅递减重入计数（count>1）时锁仍持有，续期继续
                if (code == 2)
                    LockAutoRenewal.Stop(lockKey, lockHolderId);
                return code >= 1;
            });
        }

        /// <summary>
        /// 释放可重入分布式锁（异步，自动停止续期）
        /// </summary>
        public async Task<bool> ReleaseLockAsync(string lockKey, string lockHolderId = null, bool isReentrant = false)
        {
            if (lockHolderId.IsNullOrEmpty())
                lockHolderId = VivCallContext.HolderId;

            if (string.IsNullOrWhiteSpace(lockHolderId))
                return false;

            return await ExecuteRedisAsync(lockKey, async db =>
            {
                if (!isReentrant)
                {
                    var normalReleaseScript = @"
                        if redis.call('GET', KEYS[1]) == ARGV[1] then
                            redis.call('DEL', KEYS[1])
                            return 1
                        else
                            return 0
                        end";

                    var res = await db.ScriptEvaluateAsync(normalReleaseScript, [lockKey], [lockHolderId]).ConfigureAwait(false);
                    var released = (long)res == 1;
                    // 非重入：释放即完全释放，停续期（带上持有者，避免误停刚拿到锁的新持有者的续期）
                    if (released)
                        LockAutoRenewal.Stop(lockKey, lockHolderId);
                    return released;
                }

                var scriptResult = await db.ScriptEvaluateAsync(RedisLockScripts.ReentrantRelease, [lockKey], [lockHolderId]).ConfigureAwait(false);
                var code = (long)scriptResult;
                // 仅完全释放（count 1→0，DEL）才停续期；仅递减重入计数（count>1）时锁仍持有，续期继续
                if (code == 2)
                    LockAutoRenewal.Stop(lockKey, lockHolderId);
                return code >= 1;
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// 强制释放锁（仅管理员/应急场景使用）
        /// </summary>
        public bool ForceReleaseLock(string lockKey)
        {
            // 强制释放同样要停掉后台续期任务，否则它会一直空转续查
            LockAutoRenewal.Stop(lockKey);

            var script = "return redis.call('del', KEYS[1])";
            return ExecuteRedis(lockKey, db =>
            {
                var scriptResult = db.ScriptEvaluate(script, [lockKey]);
                return (long)scriptResult > 0;
            });
        }

        /// <summary>
        /// 强制释放锁（异步，应急使用）
        /// </summary>
        public async Task<bool> ForceReleaseLockAsync(string lockKey)
        {
            // 强制释放同样要停掉后台续期任务，否则它会一直空转续查
            LockAutoRenewal.Stop(lockKey);

            var script = "return redis.call('del', KEYS[1])";
            return await ExecuteRedisAsync(lockKey, async db =>
            {
                var scriptResult = await db.ScriptEvaluateAsync(script, [lockKey]).ConfigureAwait(false);
                return (long)scriptResult > 0;
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// 执行一次续期 Lua。失败记日志并返回 false，由 <see cref="LockAutoRenewal"/> 停转。
        /// </summary>
        private async Task<bool> TryRenewAsync(string lockKey, string lockHolderId, TimeSpan expire)
        {
            try
            {
                return await ExecuteRedisAsync(lockKey, async db =>
                {
                    var result = await db.ScriptEvaluateAsync(
                        RedisLockScripts.Renew,
                        [lockKey],
                        [lockHolderId, (int)expire.TotalSeconds]).ConfigureAwait(false);
                    return (long)result == 1;
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                WriteLog($"锁续期失败 Key:{lockKey}, Error:{ex.Message}", ex);
                // 返回 false 会让 LockAutoRenewal 的续期循环停转，之后这把锁再没人续期：
                // 业务跑到一半锁自然过期，另一个实例就能拿到同一把锁。这条日志一次一条没人看，得计数。
                RedisMetrics.RecordLockRenewalStopped();
                return false;
            }
        }

        #endregion
    }
}
