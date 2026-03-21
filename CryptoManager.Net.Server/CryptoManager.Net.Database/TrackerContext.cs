using CryptoExchange.Net.SharedApis;
using CryptoManager.Net.Database.Models;
using CryptoManager.Net.Database.Projections;
using Microsoft.EntityFrameworkCore;

namespace CryptoManager.Net.Database
{
    public class TrackerContext : DbContext
    {
        public DbSet<ExchangeSymbol> Symbols { get; set; }
        public DbSet<FiatPrice> FiatPrices { get; set; }
        public DbSet<ExchangeAsset> ExchangeAssets { get; set; }
        public DbSet<Asset> Assets { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<UserQuickViewConfiguration> UserQuickViewConfigurations { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<UserApiKey> UserApiKeys { get; set; }
        public DbSet<UserUpdate> UserUpdates { get; set; }
        public DbSet<UserBalance> UserBalances { get; set; }
        public DbSet<UserExternalBalance> UserExternalBalances { get; set; }
        public DbSet<UserOrder> UserOrders { get; set; }
        public DbSet<UserTrade> UserTrades { get; set; }
        public DbSet<UserValuation> UserValuations { get; set; }

        protected TrackerContext()
        {
        }

        public TrackerContext(DbContextOptions<TrackerContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<UserTrade>().ToTable("UserTrade"); // Temp

            modelBuilder.Entity<ExternalBalanceValue>(entity => { entity.HasNoKey(); entity.ToView(null); });
            modelBuilder.Entity<ExchangeBalanceValue>(entity => { entity.HasNoKey(); entity.ToView(null); });
            modelBuilder.Entity<ExchangeUserValue>(entity => { entity.HasNoKey(); entity.ToView(null); });

            modelBuilder.Entity<ExchangeSymbol>().HasIndex(x => x.UpdateTime).IncludeProperties(x => new { x.Exchange, x.BaseAsset });
            modelBuilder.Entity<ExchangeAsset>().HasIndex(x => x.Exchange).IncludeProperties(x => new { x.Value, x.Asset });
            modelBuilder.Entity<ExchangeSymbol>().HasIndex(x => new { x.Exchange, x.DeleteTime });
            modelBuilder.Entity<ExchangeAsset>().HasIndex(x => x.AssetType).IncludeProperties(x => new { x.Value, x.Volume, x.ChangePercentage, x.Asset });

            // Postgres requires default values for non-nullable columns that may be excluded
            // from BulkInsertOrUpdateAsync PropertiesToInclude lists (SymbolsProcessService, SymbolUsdVolumeService).
            // On INSERT with excluded columns, Postgres uses the column default instead of null.
            var symbol = modelBuilder.Entity<ExchangeSymbol>();
            symbol.Property(x => x.Exchange).HasDefaultValue("");
            symbol.Property(x => x.Name).HasDefaultValue("");
            symbol.Property(x => x.BaseAsset).HasDefaultValue("");
            symbol.Property(x => x.QuoteAsset).HasDefaultValue("");
            symbol.Property(x => x.BaseAssetExchangeId).HasDefaultValue("");
            symbol.Property(x => x.QuoteAssetExchangeId).HasDefaultValue("");
            symbol.Property(x => x.BaseAssetType).HasDefaultValue(AssetType.Crypto).HasSentinel(AssetType.Crypto);
            symbol.Property(x => x.QuoteAssetType).HasDefaultValue(AssetType.Crypto).HasSentinel(AssetType.Crypto);
            symbol.Property(x => x.TickerType).HasDefaultValue(SharedTickerType.Day24H);
        }
    }
}