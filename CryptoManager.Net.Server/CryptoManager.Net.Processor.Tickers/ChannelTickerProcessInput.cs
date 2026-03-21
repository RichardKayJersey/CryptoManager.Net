using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Processor.Tickers
{
    public class ChannelTickerProcessInput(ChannelReader<PublishItem<Ticker>> channelWriter) : IProcessInput<Ticker>
    {
        public async Task<PublishItem<Ticker>?> ReadAsync(CancellationToken ct)
        {
            try
            {
                return await channelWriter.ReadAsync(ct);
            }
            catch (OperationCanceledException) { return null; }
        }
    }
}
