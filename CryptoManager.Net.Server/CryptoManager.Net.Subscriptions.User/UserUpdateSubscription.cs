using CryptoClients.Net.Interfaces;
using CryptoExchange.Net.SharedApis;
using CryptoExchange.Net.Trackers.UserData.Objects;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Subscriptions.User
{
    public class UserUpdateSubscription(int userId, IExchangeSocketClient client, UserCallbacks callbacks, CancellationTokenSource cts)
    {
        private readonly Lock _lock = new();
        private readonly List<UserCallbacks> _callbacks = [callbacks];

        public int UserId { get; set; } = userId;
        public IExchangeSocketClient SocketClient { get; set; } = client;
        public CancellationTokenSource Cts { get; set; } = cts;

        public List<string> ConnectionsIds
        {
            get
            {
                lock (_lock)
                    return _callbacks.Select(x => x.ConnectionId).ToList();
            }
        }
        public int CallbackCount
        {
            get
            {
                lock (_lock)
                    return _callbacks.Count;
            }
        }


        public void AddCallback(UserCallbacks callback)
        {
            lock (_lock)
            {
                _callbacks.Add(callback);
            }
        }

        public void Remove(string connectionId)
        {
            lock (_lock)
            {
                _callbacks.Remove(_callbacks.Single(x => x.ConnectionId == connectionId));
            }
        }

        public void Invoke(UserDataUpdate<SharedBalance[]> update)
        {
            lock (_lock)
            {
                foreach (var callback in _callbacks)
                    callback.BalanceCallback(update);
            }
        }

        public void Invoke(UserDataUpdate<SharedSpotOrder[]> update)
        {
            lock (_lock)
            {
                foreach (var callback in _callbacks)
                    callback.OrderCallback(update);
            }
        }

        public void Invoke(UserDataUpdate<SharedUserTrade[]> update)
        {
            lock (_lock)
            {
                foreach (var callback in _callbacks)
                    callback.UserTradeCallback(update);
            }
        }

        public void Invoke(SubscriptionEvent update)
        {
            lock (_lock)
            {
                foreach (var callback in _callbacks)
                    callback.StatusCallback(update);
            }
        }
    }

    public class UserCallbacks(
        string connectionId,
        Action<UserDataUpdate<SharedBalance[]>> balanceCallback,
        Action<UserDataUpdate<SharedSpotOrder[]>> orderCallback,
        Action<UserDataUpdate<SharedUserTrade[]>> userTradeCallback,
        Action<SubscriptionEvent> statusCallback)
    {
        public string ConnectionId { get; set; } = connectionId;
        public Action<UserDataUpdate<SharedBalance[]>> BalanceCallback { get; set; } = balanceCallback;
        public Action<UserDataUpdate<SharedSpotOrder[]>> OrderCallback { get; set; } = orderCallback;
        public Action<UserDataUpdate<SharedUserTrade[]>> UserTradeCallback { get; set; } = userTradeCallback;
        public Action<SubscriptionEvent> StatusCallback { get; set; } = statusCallback;
    }
}
