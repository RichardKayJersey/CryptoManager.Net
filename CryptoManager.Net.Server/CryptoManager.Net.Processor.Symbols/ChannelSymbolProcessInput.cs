using CryptoManager.Net.Models;
using System.Threading.Channels;
using CryptoManager.Net.Data;

namespace CryptoManager.Net.Processor.Symbols
{
    public class ChannelSymbolProcessInput(ChannelReader<PublishItem<Symbol>> channelWriter) : IProcessInput<Symbol>
    {
        public async Task<PublishItem<Symbol>?> ReadAsync(CancellationToken ct)
        {
            try
            {
                return await channelWriter.ReadAsync(ct);
            }
            catch (OperationCanceledException) { return null; }
        }
    }
}
