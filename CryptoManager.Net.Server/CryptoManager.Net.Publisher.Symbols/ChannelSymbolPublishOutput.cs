using System.Threading.Channels;
using CryptoManager.Net.Data;
using CryptoManager.Net.Models;

namespace CryptoManager.Net.Publisher.Symbols
{
    public class ChannelSymbolPublishOutput(ChannelWriter<PublishItem<Symbol>> channelWriter) : IPublishOutput<Symbol>
    {
        public async Task PublishAsync(PublishItem<Symbol> item)
        {
            await channelWriter.WriteAsync(item);
        }
    }
}
