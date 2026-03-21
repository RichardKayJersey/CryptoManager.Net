namespace CryptoManager.Net.Data
{
    public interface IProcessInput<T>
    {
        Task<PublishItem<T>?> ReadAsync(CancellationToken ct);
    }
}
