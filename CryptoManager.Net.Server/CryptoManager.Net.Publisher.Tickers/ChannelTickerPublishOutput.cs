using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Publisher.Tickers
{
    public class ChannelTickerPublishOutput(ChannelWriter<PublishItem<Ticker>> channelWriter) : IPublishOutput<Ticker>
    {
        public async Task PublishAsync(PublishItem<Ticker> item)
        {
            await channelWriter.WriteAsync(item);
        }
    }
}
