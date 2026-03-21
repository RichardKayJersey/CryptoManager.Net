namespace CryptoManager.Net.Data
{
    public record PublishItem<T>(string? Exchange = null)
    {
        public string? Exchange { get; set; } = Exchange;
        public IEnumerable<T> Data { get; set; } = default!;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
