namespace CryptoManager.Net.Data
{
    public interface IPublishOutput<T>
    {
        Task PublishAsync(PublishItem<T> item);
    }
}
