using Viv.Kinna.Contracts;
using Viv.Kinna.Options;

namespace Viv.Kinna.Connections
{
    internal sealed class KinnaSession<THub> : IKinnaSession<THub> where THub : class
    {
        public KinnaSession(
            IKinnaConnectionPool pool,
            IKinnaClientSender sender,
            IKinnaKeys keys,
            KinnaOptions options)
        {
            Pool = pool;
            Sender = sender;
            Keys = keys;
            Options = options;
        }

        public string Hub => typeof(THub).Name;

        public IKinnaConnectionPool Pool { get; }

        public IKinnaClientSender Sender { get; }

        public IKinnaKeys Keys { get; }

        public KinnaOptions Options { get; }
    }
}
