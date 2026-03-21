using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Analyzers
{
    public class SymbolUsdVolumeService(ILogger<SymbolUsdVolumeService> logger, IDbContextFactory<TrackerContext> contextFactory, TableWriteLock tableWriteLock)
        : IBackgroundService
    {
        private readonly ILogger _logger = logger;

        public async Task ExecuteAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await ProcessAsync(ct);
                try { await Task.Delay(5000, ct); }
                catch
                {
                    // ignored
                }
            }
        }

        private async Task ProcessAsync(CancellationToken ct)
        {
            try
            {
                await using var context = await contextFactory.CreateDbContextAsync(ct);

                // Get fiat prices
                var fiatPrices = await context.FiatPrices.ToListAsync(ct);

                // Get all symbols we need to process
                var allSymbolVolumes = await context.Symbols
                    .Select(x => new { x.Id, x.Exchange, x.QuoteAsset, x.QuoteVolume })
                    .ToListAsync(ct);

                // Get all exchange quote asset prices
                var quoteSymbols = allSymbolVolumes
                    .GroupBy(x => new { x.Exchange, x.QuoteAsset })
                    .Select(x => $"{x.Key.Exchange}-{x.Key.QuoteAsset}")
                    .ToList();

                // Get all quote asset exchange prices we need
                var quoteSymbolPrices = await context.ExchangeAssets
                    .Where(x => EF.Constant(quoteSymbols).Contains(x.Id))
                    .Select(x => new { x.Id, x.Value })
                    .ToListAsync(ct);

                var data = new List<ExchangeSymbol>(allSymbolVolumes.Count);
                foreach (var symbol in allSymbolVolumes)
                {
                    // If the price of the quote asset is known/traded on the exchange itself, use that
                    var quotePrice = quoteSymbolPrices.SingleOrDefault(x => x.Id == symbol.Exchange + symbol.QuoteAsset)?.Value;
                    if (quotePrice == null)
                    {
                        // If the quote asset is a fiat currency use the exchange rate for that
                        var fiatPrice = fiatPrices.SingleOrDefault(x => x.Id == symbol.QuoteAsset);
                        if (fiatPrice != null)
                        {
                            quotePrice = 1 / fiatPrice.Price;
                        }
                        else
                        {
                            // If there are other exchanges trading this quote asset use the average price from those
                            var otherExchangePrices = quoteSymbolPrices
                                .Where(x => x.Value != null && x.Id.EndsWith($"-{symbol.QuoteAsset}"))
                                .ToList();

                            if (!otherExchangePrices.Any())
                                continue;

                            quotePrice = otherExchangePrices.Average(x => x.Value);
                        }
                    }

                    data.Add(new ExchangeSymbol
                    {
                        Id = symbol.Id,
                        Exchange = symbol.Exchange,
                        UsdVolume = symbol.QuoteVolume * quotePrice!.Value,
                        UpdateTime = DateTime.UtcNow
                    });
                }

                var bulkConfig = new BulkConfig
                {
                    PropertiesToInclude = new List<string>
                    {
                        nameof(ExchangeSymbol.Id),
                        nameof(ExchangeSymbol.UsdVolume),
                        nameof(ExchangeSymbol.UpdateTime)
                    },
                    WithHoldlock = false
                };

                // Group by exchange and write per-exchange with per-exchange locks
                // This allows concurrent writes to different exchanges while preventing deadlocks
                var exchangeGroups = data.GroupBy(x => x.Exchange).ToList();
                var tasks = exchangeGroups.Select(async group =>
                {
                    var exchangeLock = tableWriteLock.For("Symbols", group.Key);
                    await exchangeLock.WaitAsync(ct);
                    try
                    {
                        await using var writeContext = await contextFactory.CreateDbContextAsync(ct);
                        await writeContext.BulkInsertOrUpdateAsync(group.ToList(), bulkConfig, cancellationToken: ct);
                    }
                    finally
                    {
                        exchangeLock.Release();
                    }
                });

                await Task.WhenAll(tasks);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during Symbols USD volume calculation");
            }
        }
    }
}