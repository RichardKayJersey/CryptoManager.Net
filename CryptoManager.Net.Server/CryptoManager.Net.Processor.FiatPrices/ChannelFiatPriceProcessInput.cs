using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Processor.FiatPrices
{
    public class ChannelFiatPriceProcessInput(ChannelReader<PublishItem<FiatPrice>> channelWriter) : IProcessInput<FiatPrice>
    {
        public async Task<PublishItem<FiatPrice>?> ReadAsync(CancellationToken ct)
        {
            try
            {
                return await channelWriter.ReadAsync(ct);
            }
            catch (OperationCanceledException) { return null; }
        }
    }
}
