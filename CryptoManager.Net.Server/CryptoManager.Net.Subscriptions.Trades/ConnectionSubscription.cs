using CryptoExchange.Net.Objects.Sockets;
using CryptoExchange.Net.SharedApis;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Subscriptions.Trades
{
    internal class ConnectionSubscription(string symbolId, Action<SubscriptionEvent> statusCallback, Action<DataEvent<SharedTrade[]>> dataCallback)
    {
        public string SymbolId { get; set; } = symbolId;
        public Action<SubscriptionEvent> StatusCallback { get; set; } = statusCallback;
        public Action<DataEvent<SharedTrade[]>> DataCallback { get; set; } = dataCallback;
    }
}
