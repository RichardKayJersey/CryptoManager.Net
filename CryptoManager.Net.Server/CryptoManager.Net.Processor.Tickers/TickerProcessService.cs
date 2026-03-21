using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Models;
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
        TableWriteLock tableWriteLock,
        SymbolDataCache symbolCache)
        : IBackgroundService
    {
        private CancellationToken _stoppingToken;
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
                var baseAsset = item.BaseAsset.ToUpperInvariant();
                var quoteAsset = item.QuoteAsset.ToUpperInvariant();
                var symbolId = $"{item.Exchange}-{baseAsset}-{quoteAsset}";

                var symbol = new ExchangeSymbol
                {
                    Id = symbolId,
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
                        symbol.QuoteVolume = (symbol.LowPrice.Value + symbol.HighPrice.Value) / 2 * symbol.Volume;
                    if (symbol.ChangePercentage.HasValue)
                        symbol.QuoteVolume = symbol.LastPrice * Math.Abs(symbol.ChangePercentage.Value / 200 - 1) * symbol.Volume;
                    else
                        symbol.QuoteVolume = symbol.LastPrice * symbol.Volume;
                }

                if (symbol.Volume == null)
                {
                    if (symbol.LastPrice != null)
                        symbol.Volume = symbol.QuoteVolume / symbol.LastPrice;
                }

                symbols.Add(symbol);

                // Update in-memory cache so downstream services don't need to re-query
                symbolCache.UpdatePrice(symbolId, item.Exchange, baseAsset, quoteAsset,
                    symbol.LastPrice, symbol.Volume, symbol.QuoteVolume, symbol.ChangePercentage, item.TickerType);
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

        private static decimal? ClampValue(decimal? value)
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