using System.Threading.Channels;
using CryptoManager.Net.Data;
using CryptoManager.Net.Models;

namespace CryptoManager.Net.Processor.AssetCalculation
{
    public class ChannelAssetCalculationProcessInput(ChannelReader<PublishItem<PendingAssetCalculation>> channelWriter)
        : IProcessInput<PendingAssetCalculation>
    {
        public async Task<PublishItem<PendingAssetCalculation>?> ReadAsync(CancellationToken ct)
        {
            try
            {
                return await channelWriter.ReadAsync(ct);
            }
            catch (OperationCanceledException) { return null; }
        }
    }
}
