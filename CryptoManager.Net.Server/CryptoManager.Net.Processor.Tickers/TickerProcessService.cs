using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Models;
using CryptoManager.Net.Publish;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Processor.Tickers
{
    public class TickerProcessService(
        ILogger<TickerProcessService> logger,
        IProcessInput<Ticker> processInput,
        IPublishOutput<PendingAssetCalculation> publishOutput,
        IDbContextFactory<TrackerContext> dbContextFactory,
        TableWriteLock tableWriteLock)
        : IBackgroundService
    {
        private CancellationToken _stoppingToken = default;
        private readonly ILogger _logger = logger;

        public async Task ExecuteAsync(CancellationToken ct)
        {
            _stoppingToken = ct;

            _logger.LogDebug("Starting TickerService");
            while (!_stoppingToken.IsCancellationRequested)
            {
                var input = await processInput.ReadAsync(ct);
                if (input != null)
                    await ProcessAsync(input);
            }

            _logger.LogDebug("TickerService stopped");
        }

        private async Task ProcessAsync(PublishItem<Ticker> update)
        {
            var symbols = new List<ExchangeSymbol>(update.Data.Count());
            foreach (var item in update.Data)
            {
                var symbol = new ExchangeSymbol
                {
                    Id = $"{item.Exchange}-{item.BaseAsset.ToUpperInvariant()}-{item.QuoteAsset.ToUpperInvariant()}",
                    Exchange = item.Exchange,
                    ChangePercentage = item.ChangePercentage,
                    LastPrice = ClampValue(item.LastPrice),
                    HighPrice = ClampValue(item.HighPrice),
                    LowPrice = ClampValue(item.LowPrice),
                    Volume = ClampValue(item.Volume),
                    QuoteVolume = ClampValue(item.QuoteVolume),
                    UpdateTime = DateTime.UtcNow,
                    TickerType = item.TickerType
                };

                // Try to derive some data if it's not returned by the API
                if (symbol.QuoteVolume == null)
                {
                    if (symbol is { LowPrice: not null, HighPrice: not null })
                        // Take average of high/low price as avg price
                        symbol.QuoteVolume = (symbol.LowPrice.Value + symbol.HighPrice.Value) / 2 * symbol.Volume;
                    if (symbol.ChangePercentage.HasValue)
                        // Take half of change percentage as avg price
                        symbol.QuoteVolume = (symbol.LastPrice * Math.Abs((symbol.ChangePercentage.Value / 200) - 1)) * symbol.Volume;
                    else
                        // Fallback to last price as avg price     
                        symbol.QuoteVolume = symbol.LastPrice * symbol.Volume;
                }

                if (symbol.Volume == null)
                {
                    if (symbol.LastPrice != null)
                        // Take the quote asset divided by the last price. Not very accurate..
                        symbol.Volume = symbol.QuoteVolume / symbol.LastPrice;
                }

                symbols.Add(symbol);
            }

            var bulkConfig = new BulkConfig
            {
                PropertiesToInclude = [
                    nameof(ExchangeSymbol.Id),
                    nameof(ExchangeSymbol.ChangePercentage),
                    nameof(ExchangeSymbol.LastPrice),
                    nameof(ExchangeSymbol.HighPrice),
                    nameof(ExchangeSymbol.LowPrice),
                    nameof(ExchangeSymbol.Volume),
                    nameof(ExchangeSymbol.QuoteVolume),
                    nameof(ExchangeSymbol.UpdateTime),
                    nameof(ExchangeSymbol.TickerType)
                ],
                WithHoldlock = false
            };

            // Group by exchange and write per-exchange with per-exchange locks
            // This allows concurrent writes to different exchanges while preventing deadlocks
            var exchangeGroups = symbols.GroupBy(x => x.Exchange).ToList();
            var tasks = exchangeGroups.Select(async group =>
            {
                var exchangeLock = tableWriteLock.For("Symbols", group.Key);
                await exchangeLock.WaitAsync(_stoppingToken);
                try
                {
                    await using var context = await dbContextFactory.CreateDbContextAsync(_stoppingToken);
                    await context.BulkUpdateAsync(group.ToList(), bulkConfig, cancellationToken: _stoppingToken);
                }
                finally
                {
                    exchangeLock.Release();
                }
            });

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process Ticker update");
            }

            await publishOutput.PublishAsync(new PublishItem<PendingAssetCalculation>
            {
                Data = update.Data.Select(x => new PendingAssetCalculation { Exchange = x.Exchange, Asset = x.BaseAsset })
            });
        }

        private decimal? ClampValue(decimal? value)
        {
            switch (value)
            {
                case null:
                    return null;
                case > 99999999999999999999m:
                    value = 99999999999999999999m;
                    break;
            }

            return Math.Round(value.Value, 8);
        }
    }
}