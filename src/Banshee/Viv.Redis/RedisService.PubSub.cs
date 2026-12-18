using StackExchange.Redis;
using System;
using System.Threading.Tasks;
using Viv.Delusion.Extension;

#nullable disable warnings
#nullable enable annotations
namespace Viv.Redis
{
    public partial class RedisService
    {
        #region 发布订阅

        public long Publish(string channel, object message)
        {
            if (message == null) return 0;
            var redisMessage = message.ToJson();
            var redisChannel = RedisChannel.Literal(channel);
            return ExecuteRedis(channel, x => x.Publish(redisChannel, redisMessage));
        }

        public async Task<long> PublishAsync(string channel, object message)
        {
            if (message == null) return 0;
            var redisMessage = message.ToJson();
            var redisChannel = RedisChannel.Literal(channel);
            return await ExecuteRedisAsync(channel, x => x.PublishAsync(redisChannel, redisMessage)).ConfigureAwait(false);
        }

        public void Subscribe<T>(string channel, Action<T> action)
        {
            if (string.IsNullOrEmpty(channel) || action == null) return;
            var redisChannel = RedisChannel.Literal(channel);
            ExecuteRedis(channel, x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                subscriber.Subscribe(redisChannel, (_, msg) =>
                {
                    if (!msg.IsNull)
                    {
                        var data = ReadRedis<T>(msg);
                        action.Invoke(data);
                    }
                });
                return true;
            });
        }

        public async Task SubscribeAsync<T>(string channel, Action<T> action)
        {
            if (string.IsNullOrEmpty(channel) || action == null) return;
            var redisChannel = RedisChannel.Literal(channel);
            await ExecuteRedisAsync(channel, async x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                // 这个 lambda 不能标 async：委托类型是 Action<RedisChannel, RedisValue>，
                // 标了 async 又没 await 会编译成 async void —— 反序列化或 action 抛异常时没有 Task 承载，
                // 异常直接抛到线程池，未处理就是进程终止（同时报 CS1998）。体内本来就全是同步调用。
                await subscriber.SubscribeAsync(redisChannel, (_, msg) =>
                {
                    if (!msg.IsNull)
                    {
                        var data = ReadRedis<T>(msg);
                        action.Invoke(data);
                    }
                }).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }

        public void Unsubscribe(string channel)
        {
            if (string.IsNullOrEmpty(channel)) return;
            var redisChannel = RedisChannel.Literal(channel);
            ExecuteRedis(channel, x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                subscriber.Unsubscribe(redisChannel);
                return true;
            });
        }

        public void UnsubscribeAll()
        {
            ExecuteRedis(NoKey, x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                subscriber.UnsubscribeAll();
                return true;
            });
        }

        public async Task UnsubscribeAsync(string channel)
        {
            if (string.IsNullOrEmpty(channel)) return;
            var redisChannel = RedisChannel.Literal(channel);
            await ExecuteRedisAsync(channel, async x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                await subscriber.UnsubscribeAsync(redisChannel).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }

        public async Task UnsubscribeAllAsync()
        {
            await ExecuteRedisAsync(NoKey, async x =>
            {
                var subscriber = x.Multiplexer.GetSubscriber();
                await subscriber.UnsubscribeAllAsync().ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }

        #endregion
    }
}
