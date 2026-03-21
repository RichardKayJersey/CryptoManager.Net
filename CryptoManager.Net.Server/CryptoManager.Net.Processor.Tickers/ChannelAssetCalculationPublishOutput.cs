using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Processor.Tickers
{
    public class ChannelAssetCalculationPublishOutput(ChannelWriter<PublishItem<PendingAssetCalculation>> channelWriter)
        : IPublishOutput<PendingAssetCalculation>
    {
        public async Task PublishAsync(PublishItem<PendingAssetCalculation> item)
        {
            await channelWriter.WriteAsync(item);
        }
    }
}
