
using CryptoManager.Net.Database;
using Microsoft.EntityFrameworkCore;

namespace CryptoManager.Net.Services
{
    public class MigrationManager(
        ILogger<MigrationManager> logger,
        IDbContextFactory<TrackerContext> contextFactory)
        : IHostedService
    {
        private readonly ILogger _logger = logger;
        // Should probably be a setting. Can be false if migrations are managed through a CI/CD pipeline
        private readonly bool _applyMigrations = true;

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

            // Ensure the database exists, create it if it doesn't
            if (!await context.Database.CanConnectAsync(cancellationToken))
            {
                _logger.LogInformation("Database does not exist, creating and applying all migrations");
                await context.Database.MigrateAsync(cancellationToken);
                _logger.LogInformation("Database created and migrations applied");
                return;
            }

            _logger.LogInformation("Checking for migrations");

            IEnumerable<string>? pending;
            try
            {
                pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Failed to check for pending migrations; check DB accessibility");
                throw;
            }

            var enumerable = pending as string[] ?? pending.ToArray();
            if (enumerable.Any())
            {
                _logger.LogInformation("Migrations pending:");
                foreach (var migration in enumerable)
                    _logger.LogInformation(migration);

                if (_applyMigrations)
                {
                    _logger.LogInformation("Applying pending migrations");
                    await context.Database.MigrateAsync(cancellationToken);
                    _logger.LogInformation("Pending migrations applied");
                }
            }
            else
            {
                _logger.LogInformation("No pending migrations");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
