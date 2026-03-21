using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Publish;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Analyzers
{
    public class SymbolUsdVolumeService : IBackgroundService
    {
        private readonly ILogger _logger;
        private readonly IDbContextFactory<TrackerContext> _contextFactory;
        private readonly SemaphoreSlim _symbolsLock;

        public SymbolUsdVolumeService(ILogger<SymbolUsdVolumeService> logger, IDbContextFactory<TrackerContext> contextFactory, TableWriteLock tableWriteLock)
        {
            _logger = logger;
            _contextFactory = contextFactory;
            _symbolsLock = tableWriteLock.For("Symbols");
        }

        public async Task ExecuteAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await ProcessAsync(ct);
                try { await Task.Delay(5000, ct); } catch { }
            }
        }

        private async Task ProcessAsync(CancellationToken ct)
        {
            try
            {
                await using var context = _contextFactory.CreateDbContext();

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
                        UsdVolume = symbol.QuoteVolume * quotePrice!.Value,
                        UpdateTime = DateTime.UtcNow
                    });
                }

                await _symbolsLock.WaitAsync(ct);
                try
                {
                    await context.BulkInsertOrUpdateAsync(data, new BulkConfig
                    {
                        PropertiesToInclude = new List<string>
                        {
                            nameof(ExchangeSymbol.Id),
                            nameof(ExchangeSymbol.UsdVolume),
                            nameof(ExchangeSymbol.UpdateTime)
                        },
                        WithHoldlock = false
                    });
                }
                finally
                {
                    _symbolsLock.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during Symbols USD volume calculation");
            }
        }
    }
}