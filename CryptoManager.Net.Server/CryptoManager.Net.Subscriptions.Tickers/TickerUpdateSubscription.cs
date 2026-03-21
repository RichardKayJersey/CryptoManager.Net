using CryptoExchange.Net.Objects.Sockets;

namespace CryptoManager.Net.Subscriptions.Tickers
{
    internal class TickerUpdateSubscription(int subscriptionCount, UpdateSubscription updateSubscription)
    {
        public int SubscriptionCount { get; set; } = subscriptionCount;
        public UpdateSubscription UpdateSubscription { get; set; } = updateSubscription;
    }
}
