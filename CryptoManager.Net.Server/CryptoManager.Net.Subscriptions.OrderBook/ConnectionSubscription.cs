using CryptoExchange.Net.Objects.Sockets;
using CryptoExchange.Net.SharedApis;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Subscriptions.OrderBook
{
    internal class ConnectionSubscription(string symbolId, Action<SubscriptionEvent> statusCallback, Action<DataEvent<SharedOrderBook>> dataCallback)
    {
        public string SymbolId { get; set; } = symbolId;
        public Action<SubscriptionEvent> StatusCallback { get; set; } = statusCallback;
        public Action<DataEvent<SharedOrderBook>> DataCallback { get; set; } = dataCallback;
    }
}
