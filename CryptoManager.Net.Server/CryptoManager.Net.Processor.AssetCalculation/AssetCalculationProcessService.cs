using System.Diagnostics;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Models;
using CryptoManager.Net.Publish;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Processor.AssetCalculation
{
    public class AssetCalculationProcessService(
        ILogger<AssetCalculationProcessService> logger,
        IProcessInput<PendingAssetCalculation> processInput,
        IDbContextFactory<TrackerContext> dbContextFactory,
        SymbolDataCache symbolCache)
        : IBackgroundService
    {
        private CancellationToken _stoppingToken;
        private readonly ILogger _logger = logger;
        private DateTime _lastLog;

        public async Task ExecuteAsync(CancellationToken ct)
        {
            _stoppingToken = ct;

            _logger.LogDebug("Starting AssetCalculationService");
            while (!_stoppingToken.IsCancellationRequested)
            {
                var input = await processInput.ReadAsync(ct);
                if (input != null)
                    await ProcessAsync(input);
            }

            _logger.LogDebug("AssetCalculationService stopped");
        }

        private async Task ProcessAsync(PublishItem<PendingAssetCalculation> update)
        {
            var sw = Stopwatch.StartNew();
            await using var context = await dbContextFactory.CreateDbContextAsync(_stoppingToken);

            try
            {
                var ids = update.Data.Select(x => $"{x.Exchange}-{x.Asset}").ToList();
                IEnumerable<ExchangeAsset> data;

                if (symbolCache.HasData)
                {
                    // Fast path: read from in-memory cache (no DB round-trip)
                    data = CalculateFromCache(ids);
                }
                else
                {
                    // Fallback: first startup before symbols/tickers have populated the cache
                    data = await CalculateFromDatabaseAsync(context, ids);
                }

                await context.BulkInsertOrUpdateAsync(data, new BulkConfig { WithHoldlock = false }, cancellationToken: _stoppingToken);
                sw.Stop();

                if (DateTime.UtcNow - _lastLog > TimeSpan.FromMinutes(1))
                {
                    _lastLog = DateTime.UtcNow;
                    _logger.LogInformation("Exchange asset calculation done in {Elapsed}ms for {Count} items", sw.ElapsedMilliseconds, update.Data.Count());
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in asset calculation");
            }
        }

        private IEnumerable<ExchangeAsset> CalculateFromCache(List<string> baseAssetExchangeIds)
        {
            var groups = symbolCache.GetGroupedByExchangeAsset(baseAssetExchangeIds);
            return groups.Select(x =>
            {
                var first = x.First();
                return new ExchangeAsset
                {
                    Id = $"{x.Key.Exchange}-{x.Key.BaseAsset}",
                    Asset = x.Key.BaseAsset,
                    AssetType = first.BaseAssetType,
                    Exchange = x.Key.Exchange,
                    ChangePercentage = x.Where(s => (s.QuoteAssetType == AssetType.Stable || s.QuoteAsset == "USD") && s.ChangePercentage != null)
                                        .Select(s => s.ChangePercentage)
                                        .DefaultIfEmpty(null)
                                        .Average(),
                    Value = x.Where(s => (s.QuoteAssetType == AssetType.Stable || s.QuoteAsset == "USD") && s.LastPrice != null)
                             .Select(s => s.LastPrice)
                             .DefaultIfEmpty(null)
                             .Average(),
                    Volume = x.Sum(s => s.Volume ?? 0),
                    UpdateTime = DateTime.UtcNow,
                    TickerType = first.TickerType
                };
            });
        }

        private async Task<IEnumerable<ExchangeAsset>> CalculateFromDatabaseAsync(TrackerContext context, List<string> ids)
        {
            var symbolData = await context.Symbols
                            .Where(x => ids.Contains(x.BaseAssetExchangeId))
                            .Select(x => new { x.Exchange, x.BaseAsset, x.BaseAssetType, x.QuoteAsset, x.QuoteAssetType, x.ChangePercentage, x.Volume, x.LastPrice, x.TickerType })
                            .GroupBy(x => new { x.Exchange, x.BaseAsset })
                            .ToListAsync(cancellationToken: _stoppingToken);

            return symbolData.Select(x =>
            {
                var first = x.First();
                return new ExchangeAsset
                {
                    Id = $"{first.Exchange}-{first.BaseAsset}",
                    Asset = first.BaseAsset,
                    AssetType = first.BaseAssetType,
                    Exchange = first.Exchange,
                    ChangePercentage = x.Where(s => (s.QuoteAssetType == AssetType.Stable || s.QuoteAsset == "USD") && s.ChangePercentage != null).Average(s => s.ChangePercentage),
                    Value = x.Where(s => (s.QuoteAssetType == AssetType.Stable || s.QuoteAsset == "USD") && s.LastPrice != null).Average(s => s.LastPrice),
                    Volume = x.Sum(s => s.Volume ?? 0),
                    UpdateTime = DateTime.UtcNow,
                    TickerType = first.TickerType
                };
            });
        }
    }
}