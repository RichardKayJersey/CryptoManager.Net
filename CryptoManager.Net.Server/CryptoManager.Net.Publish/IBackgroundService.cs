namespace CryptoManager.Net.Data
{
    public interface IBackgroundService
    {
        Task ExecuteAsync(CancellationToken ct);
    }
}
