using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Models;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Processor.Symbols
{
    public class SymbolsProcessService(
        IConfiguration configuration,
        ILogger<SymbolsProcessService> logger,
        IProcessInput<Symbol> processInput,
        IPublishOutput<PendingAssetCalculation> assetCalcOutput,
        IDbContextFactory<TrackerContext> dbContextFactory,
        TableWriteLock tableWriteLock,
        SymbolDataCache symbolCache)
        : IBackgroundService
    {
        private CancellationToken _stoppingToken;
        private readonly ILogger _logger = logger;
        private readonly string[] _usdStableAssets = configuration.GetValue<string>("UsdStableAssets")!.Split(";");
        private readonly string[] _fiatAssets = configuration.GetValue<string>("FiatAssets")!.Split(";");
        private readonly string[] _leveragedTokens = configuration.GetValue<string>("LeveragedTokens")!.Split(";");

        public async Task ExecuteAsync(CancellationToken ct)
        {
            _stoppingToken = ct;

            _logger.LogDebug("Starting SymbolService");
            while (!_stoppingToken.IsCancellationRequested)
            {
                var input = await processInput.ReadAsync(ct);
                if (input != null)
                    await ProcessAsync(input);
            }

            _logger.LogDebug("SymbolService stopped");
        }

        private async Task ProcessAsync(PublishItem<Symbol> update)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(_stoppingToken);

            // Get the names of all symbols for the exchange currently in the DB, so we know which ones are no longer returned
            var exchangeSymbols = await context.Symbols.Where(x => x.Exchange == update.Exchange && x.DeleteTime == null).Select(x => x.Id).ToHashSetAsync();

            var symbols = new List<ExchangeSymbol>();
            foreach (var item in update.Data)
            {
                var baseAsset = item.BaseAsset.ToUpperInvariant();
                var quoteAsset = item.QuoteAsset.ToUpperInvariant();
                var id = $"{update.Exchange}-{baseAsset}-{quoteAsset}";

                if (baseAsset == quoteAsset)
                    continue;

                var baseAssetType = GetAssetType(item.BaseAsset, true);
                var quoteAssetType = GetAssetType(item.QuoteAsset, false);

                var symbol = new ExchangeSymbol
                {
                    Id = id,
                    Exchange = update.Exchange!,
                    BaseAssetExchangeId = $"{update.Exchange}-{baseAsset}",
                    QuoteAssetExchangeId = $"{update.Exchange}-{quoteAsset}",
                    Name = item.Name,
                    BaseAsset = baseAsset,
                    QuoteAsset = quoteAsset,
                    MinNotionalValue = item.MinNotionalValue,
                    MinTradeQuantity = item.MinTradeQuantity,
                    PriceDecimals = item.PriceDecimals,
                    PriceSignificantFigures = item.PriceSignificantFigures,
                    QuantityDecimals = item.QuantityDecimals,
                    QuantityStep = item.QuantityStep,
                    BaseAssetType = baseAssetType,
                    QuoteAssetType = quoteAssetType,
                    Enabled = item.Trading,
                    UpdateTime = DateTime.UtcNow,
                    DeleteTime = null
                };

                symbols.Add(symbol);
                exchangeSymbols.Remove(id);

                // Update in-memory cache with asset type metadata
                symbolCache.UpdateMetadata(id, update.Exchange!, baseAsset, quoteAsset, baseAssetType, quoteAssetType);
            }

            // Any symbols no longer returned should be set to deleted in DB
            var symbolsToRemove = new List<ExchangeSymbol>();
            foreach (var item in exchangeSymbols)
            {
                symbolsToRemove.Add(new ExchangeSymbol
                {
                    Id = item,
                    Exchange = update.Exchange!,
                    LastPrice = null,
                    HighPrice = null,
                    LowPrice = null,
                    Volume = 0,
                    QuoteVolume = 0,
                    ChangePercentage = null,
                    Enabled = false,
                    UpdateTime = DateTime.UtcNow,
                    DeleteTime = DateTime.UtcNow
                });

                // Remove de-listed symbols from cache
                symbolCache.Remove(item);
            }

            var exchangeLock = tableWriteLock.For("Symbols", update.Exchange);
            try
            {
                await exchangeLock.WaitAsync(_stoppingToken);
                try
                {
                    await context.BulkInsertOrUpdateAsync(symbols, new BulkConfig
                    {
                        PropertiesToInclude = [
                            nameof(ExchangeSymbol.Id),
                            nameof(ExchangeSymbol.Exchange),
                            nameof(ExchangeSymbol.Name),
                            nameof(ExchangeSymbol.BaseAsset),
                            nameof(ExchangeSymbol.BaseAssetExchangeId),
                            nameof(ExchangeSymbol.QuoteAsset),
                            nameof(ExchangeSymbol.QuoteAssetExchangeId),
                            nameof(ExchangeSymbol.MinNotionalValue),
                            nameof(ExchangeSymbol.MinTradeQuantity),
                            nameof(ExchangeSymbol.PriceDecimals),
                            nameof(ExchangeSymbol.PriceSignificantFigures),
                            nameof(ExchangeSymbol.QuantityDecimals),
                            nameof(ExchangeSymbol.QuantityStep),
                            nameof(ExchangeSymbol.BaseAssetType),
                            nameof(ExchangeSymbol.QuoteAssetType),
                            nameof(ExchangeSymbol.Enabled),
                            nameof(ExchangeSymbol.UpdateTime),
                            nameof(ExchangeSymbol.DeleteTime)
                        ],
                        WithHoldlock = false
                    }, cancellationToken: _stoppingToken);
                }
                finally
                {
                    exchangeLock.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process updated symbols in Symbol update");
            }

            if (symbolsToRemove.Count > 0)
            {
                try
                {
                    await exchangeLock.WaitAsync(_stoppingToken);
                    try
                    {
                        await context.BulkInsertOrUpdateAsync(symbolsToRemove, new BulkConfig
                        {
                            PropertiesToInclude = [
                                nameof(ExchangeSymbol.Id),
                                nameof(ExchangeSymbol.Exchange),
                                nameof(ExchangeSymbol.LastPrice),
                                nameof(ExchangeSymbol.HighPrice),
                                nameof(ExchangeSymbol.LowPrice),
                                nameof(ExchangeSymbol.Volume),
                                nameof(ExchangeSymbol.QuoteVolume),
                                nameof(ExchangeSymbol.ChangePercentage),
                                nameof(ExchangeSymbol.Enabled),
                                nameof(ExchangeSymbol.UpdateTime),
                                nameof(ExchangeSymbol.DeleteTime)
                            ],
                            WithHoldlock = false
                        }, cancellationToken: _stoppingToken);
                    }
                    finally
                    {
                        exchangeLock.Release();
                    }

                    // When a symbol is removed the asset stats should be recalculated
                    await assetCalcOutput.PublishAsync(new PublishItem<PendingAssetCalculation>
                    {
                        Data = symbolsToRemove.Select(x => new PendingAssetCalculation { Exchange = x.Exchange, Asset = x.Id.Split('-')[1] })
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process removed symbols in Symbol update");
                }
            }
        }

        private AssetType GetAssetType(string asset, bool checkLeveraged)
        {
            if (_usdStableAssets.Contains(asset))
                return AssetType.Stable;

            if (_fiatAssets.Contains(asset))
                return AssetType.Fiat;

            if (checkLeveraged && _leveragedTokens.Any(asset.Contains))
                return AssetType.LeveragedToken;

            return AssetType.Crypto;
        }
    }
}