using CryptoManager.Net.Data;
using CryptoManager.Net.Database;
using CryptoManager.Net.Database.Models;
using EFCore.BulkExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CryptoManager.Net.Analyzers
{
    public class UserPortfolioSnapshotService(ILogger<UserPortfolioSnapshotService> logger, IDbContextFactory<TrackerContext> dbContextFactory)
        : IBackgroundService
    {
        private readonly ILogger _logger = logger;

        public async Task ExecuteAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await using (var context = await dbContextFactory.CreateDbContextAsync(ct))
                {
                    try
                    {
                        var allUserExchangeBalances = await context.AllUserExchangeBalances().ToListAsync(cancellationToken: ct);
                        var allUserExternalBalances = await context.AllUserExternalBalances().ToListAsync(cancellationToken: ct);
                        var timestamp = DateTime.UtcNow;

                        var data = new Dictionary<int, UserValuation>();
                        foreach (var item in allUserExchangeBalances)
                        {
                            data.Add(item.UserId, new UserValuation
                            {
                                Id = Guid.NewGuid().ToString(),
                                UserId = item.UserId,
                                Value = item.UsdValue,
                                Timestamp = timestamp
                            });
                        }

                        foreach (var item in allUserExternalBalances)
                        {
                            if (!data.TryGetValue(item.UserId, out var valuation))
                            {
                                valuation = new UserValuation { Id = Guid.NewGuid().ToString(), UserId = item.UserId, Timestamp = timestamp };
                                data.Add(item.UserId, valuation);
                            }

                            valuation.Value += item.UsdValue;
                        }

                        await context.BulkInsertOrUpdateAsync(data.Values.ToList(), new BulkConfig { WithHoldlock = false }, cancellationToken: ct);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to process user portfolio snapshot");
                        return;
                    }
                }

                try { await Task.Delay(GetWait(), ct); }
                catch (Exception)
                {
                    // ignored
                }
            }
        }

        private static TimeSpan GetWait()
        {
            var time = DateTime.UtcNow;
            var offset = new DateTime(time.Year, time.Month, time.Day, time.Hour, 0, 0, DateTimeKind.Utc).AddHours(1);
            return offset - time;
        }
    }
}
