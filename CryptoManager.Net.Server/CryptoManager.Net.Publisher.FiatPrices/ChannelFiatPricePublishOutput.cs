using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Publisher.FiatPrices
{
    public class ChannelFiatPricePublishOutput(ChannelWriter<PublishItem<FiatPrice>> channelWriter) : IPublishOutput<FiatPrice>
    {
        public async Task PublishAsync(PublishItem<FiatPrice> item)
        {
            await channelWriter.WriteAsync(item);
        }
    }
}
