using CryptoExchange.Net.Objects.Sockets;

namespace CryptoManager.Net.Subscriptions.Trades
{
    internal class TradeUpdateSubscription(int subscriptionCount, UpdateSubscription updateSubscription)
    {
        public int SubscriptionCount { get; set; } = subscriptionCount;
        public UpdateSubscription UpdateSubscription { get; set; } = updateSubscription;
    }
}
