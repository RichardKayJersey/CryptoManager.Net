using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Analyzers
{
    public class SymbolUsdVolumeService(
        ILogger<SymbolUsdVolumeService> logger,
        IDbContextFactory<TrackerContext> contextFactory,
        TableWriteLock tableWriteLock,
        SymbolDataCache symbolCache)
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

                // Get fiat prices (small table, always from DB)
                var fiatPrices = await context.FiatPrices.ToListAsync(ct);

                // Get symbol data from cache if available, otherwise fall back to DB
                List<SymbolVolumeData> allSymbolVolumes;
                if (symbolCache.HasData)
                {
                    allSymbolVolumes = symbolCache.GetAllSymbols()
                        .Select(x => new SymbolVolumeData { Id = x.Id, Exchange = x.Exchange, QuoteAsset = x.QuoteAsset, QuoteVolume = x.QuoteVolume })
                        .ToList();
                }
                else
                {
                    allSymbolVolumes = await context.Symbols
                        .Select(x => new SymbolVolumeData { Id = x.Id, Exchange = x.Exchange, QuoteAsset = x.QuoteAsset, QuoteVolume = x.QuoteVolume })
                        .ToListAsync(ct);
                }

                // Build distinct list of quote asset exchange IDs we need prices for
                var quoteSymbols = allSymbolVolumes
                    .GroupBy(x => new { x.Exchange, x.QuoteAsset })
                    .Select(x => $"{x.Key.Exchange}-{x.Key.QuoteAsset}")
                    .ToList();

                // Get quote asset prices (small result set relative to symbols)
                var quoteSymbolPrices = await context.ExchangeAssets
                    .Where(x => EF.Constant(quoteSymbols).Contains(x.Id))
                    .Select(x => new { x.Id, x.Value })
                    .ToListAsync(ct);

                // Build a lookup for fast access
                var quotePriceLookup = quoteSymbolPrices
                    .Where(x => x.Value != null)
                    .ToDictionary(x => x.Id, x => x.Value);

                var data = new List<ExchangeSymbol>(allSymbolVolumes.Count);
                foreach (var symbol in allSymbolVolumes)
                {
                    var quoteKey = $"{symbol.Exchange}-{symbol.QuoteAsset}";

                    // Try exchange-specific price first
                    if (!quotePriceLookup.TryGetValue(quoteKey, out var quotePrice))
                    {
                        // Try fiat exchange rate
                        var fiatPrice = fiatPrices.SingleOrDefault(x => x.Id == symbol.QuoteAsset);
                        if (fiatPrice != null)
                        {
                            quotePrice = 1 / fiatPrice.Price;
                        }
                        else
                        {
                            // Average from other exchanges trading this quote asset
                            var otherPrices = quotePriceLookup
                                .Where(x => x.Key.EndsWith($"-{symbol.QuoteAsset}"))
                                .Select(x => x.Value)
                                .ToList();

                            if (otherPrices.Count == 0)
                                continue;

                            quotePrice = otherPrices.Average();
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
                    PropertiesToInclude =
                    [
                        nameof(ExchangeSymbol.Id),
                        nameof(ExchangeSymbol.UsdVolume),
                        nameof(ExchangeSymbol.UpdateTime)
                    ],
                    WithHoldlock = false
                };

                // Group by exchange and write per-exchange with per-exchange locks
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

        private class SymbolVolumeData
        {
            public string Id { get; init; } = string.Empty;
            public string Exchange { get; init; } = string.Empty;
            public string QuoteAsset { get; init; } = string.Empty;
            public decimal? QuoteVolume { get; init; }
        }
    }
}