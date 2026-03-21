using CryptoExchange.Net.SharedApis;
using CryptoManager.Net.Database.Models;
using System.Collections.Concurrent;

namespace CryptoManager.Net.Database
{
    /// <summary>
    /// In-memory cache of symbol data used to eliminate redundant database queries
    /// in the asset calculation and USD volume pipelines.
    /// Updated by TickerProcessService (prices) and SymbolsProcessService (metadata).
    /// Read by AssetCalculationProcessService and SymbolUsdVolumeService.
    /// Register as a singleton in DI.
    /// </summary>
    public class SymbolDataCache
    {
        private readonly ConcurrentDictionary<string, CachedSymbol> _symbols = new();

        /// <summary>
        /// Update price data for a symbol (called from TickerProcessService after writing to DB)
        /// </summary>
        public void UpdatePrice(string symbolId, string exchange, string baseAsset, string quoteAsset,
            decimal? lastPrice, decimal? volume, decimal? quoteVolume, decimal? changePercentage, SharedTickerType tickerType)
        {
            _symbols.AddOrUpdate(symbolId,
                _ => new CachedSymbol
                {
                    Exchange = exchange,
                    BaseAsset = baseAsset,
                    QuoteAsset = quoteAsset,
                    LastPrice = lastPrice,
                    Volume = volume,
                    QuoteVolume = quoteVolume,
                    ChangePercentage = changePercentage,
                    TickerType = tickerType
                },
                (_, existing) =>
                {
                    existing.LastPrice = lastPrice;
                    existing.Volume = volume;
                    existing.QuoteVolume = quoteVolume;
                    existing.ChangePercentage = changePercentage;
                    existing.TickerType = tickerType;
                    return existing;
                });
        }

        /// <summary>
        /// Update metadata for a symbol (called from SymbolsProcessService after writing to DB)
        /// </summary>
        public void UpdateMetadata(string symbolId, string exchange, string baseAsset, string quoteAsset,
            AssetType baseAssetType, AssetType quoteAssetType)
        {
            _symbols.AddOrUpdate(symbolId,
                _ => new CachedSymbol
                {
                    Exchange = exchange,
                    BaseAsset = baseAsset,
                    QuoteAsset = quoteAsset,
                    BaseAssetType = baseAssetType,
                    QuoteAssetType = quoteAssetType,
                    HasMetadata = true
                },
                (_, existing) =>
                {
                    existing.BaseAssetType = baseAssetType;
                    existing.QuoteAssetType = quoteAssetType;
                    existing.HasMetadata = true;
                    return existing;
                });
        }

        /// <summary>
        /// Remove a symbol from the cache (called when symbols are delisted)
        /// </summary>
        public void Remove(string symbolId)
        {
            _symbols.TryRemove(symbolId, out _);
        }

        /// <summary>
        /// Get all cached symbols for a set of BaseAssetExchangeIds (e.g. "Binance-BTC"),
        /// grouped by (Exchange, BaseAsset) matching the pattern used by AssetCalculationProcessService.
        /// Only returns entries that have metadata populated (i.e. SymbolsProcessService has run).
        /// </summary>
        public List<IGrouping<(string Exchange, string BaseAsset), CachedSymbol>> GetGroupedByExchangeAsset(List<string> baseAssetExchangeIds)
        {
            var idSet = new HashSet<string>(baseAssetExchangeIds);
            return _symbols.Values
                .Where(x => x.HasMetadata && idSet.Contains($"{x.Exchange}-{x.BaseAsset}"))
                .GroupBy(x => (x.Exchange, x.BaseAsset))
                .ToList();
        }

        /// <summary>
        /// Get all cached symbols as a flat list.
        /// Used by SymbolUsdVolumeService to avoid querying the Symbols table.
        /// </summary>
        public List<CachedSymbol> GetAllSymbols()
        {
            return _symbols.Values.ToList();
        }

        /// <summary>
        /// Returns true if the cache has been populated with metadata from SymbolsProcessService
        /// </summary>
        public bool HasData => !_symbols.IsEmpty;
    }

    public class CachedSymbol
    {
        public string Exchange { get; set; } = string.Empty;
        public string BaseAsset { get; set; } = string.Empty;
        public string QuoteAsset { get; set; } = string.Empty;
        public AssetType BaseAssetType { get; set; }
        public AssetType QuoteAssetType { get; set; }
        public decimal? LastPrice { get; set; }
        public decimal? Volume { get; set; }
        public decimal? QuoteVolume { get; set; }
        public decimal? ChangePercentage { get; set; }
        public CryptoExchange.Net.SharedApis.SharedTickerType TickerType { get; set; }

        /// <summary>
        /// True if metadata (asset types) has been set by SymbolsProcessService
        /// </summary>
        public bool HasMetadata { get; set; }

        /// <summary>
        /// Composite Id in the format "Exchange-BaseAsset-QuoteAsset"
        /// </summary>
        public string Id => $"{Exchange}-{BaseAsset}-{QuoteAsset}";
    }
}