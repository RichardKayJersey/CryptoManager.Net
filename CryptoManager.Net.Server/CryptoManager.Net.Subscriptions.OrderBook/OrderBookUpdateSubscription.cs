using CryptoExchange.Net.Interfaces;

namespace CryptoManager.Net.Subscriptions.OrderBook
{
    internal class OrderBookUpdateSubscription(int subscriptionCount, Task updateTask, ISymbolOrderBook updateSubscription)
    {
        public int SubscriptionCount { get; set; } = subscriptionCount;
        public Task UpdateTask { get; set; } = updateTask;
        public ISymbolOrderBook UpdateSubscription { get; set; } = updateSubscription;
    }
}
