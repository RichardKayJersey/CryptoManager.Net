namespace CryptoManager.Net.Data
{
    public class SubscriptionEvent(StreamStatus status)
    {
        public string? Exchange { get; set; }
        public StreamStatus Status { get; set; } = status;
    }

    public enum StreamStatus
    {
        Interrupted,
        Restored,
        Failed
    }
}
