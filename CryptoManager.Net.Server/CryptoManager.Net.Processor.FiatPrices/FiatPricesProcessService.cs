using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Processor.FiatPrices
{
    public class FiatPricesProcessService(
        ILogger<FiatPricesProcessService> logger,
        IProcessInput<Models.FiatPrice> publishOutput,
        IDbContextFactory<TrackerContext> dbContextFactory)
        : IBackgroundService
    {
        private CancellationToken _stoppingToken = default;
        private readonly ILogger _logger = logger;

        public async Task ExecuteAsync(CancellationToken ct)
        {
            _stoppingToken = ct;

            _logger.LogDebug("Starting SymbolService");
            while (!_stoppingToken.IsCancellationRequested)
            {
                var input = await publishOutput.ReadAsync(ct);
                if (input != null)
                    await ProcessAsync(input);
            }

            _logger.LogDebug("SymbolService stopped");
        }

        private async Task ProcessAsync(PublishItem<Models.FiatPrice> update)
        {
            var context = await dbContextFactory.CreateDbContextAsync(_stoppingToken);

            var fiatPrices = new List<Database.Models.FiatPrice>();
            foreach (var item in update.Data)
            {
                var symbol = new Database.Models.FiatPrice
                {
                    Id = item.Currency,
                    Price = item.Price,
                    UpdateTime = DateTime.UtcNow
                };

                fiatPrices.Add(symbol);
            }

            try
            {
                await context.BulkInsertOrUpdateAsync(fiatPrices, new BulkConfig { WithHoldlock = false }, cancellationToken: _stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process Fiat prices update");
            }
        }
    }
}
