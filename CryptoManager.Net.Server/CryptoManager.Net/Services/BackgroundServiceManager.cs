using CryptoManager.Net.Data;

namespace CryptoManager.Net.Services
{
    public class BackgroundServiceManager(IEnumerable<IBackgroundService> backgroundServices) : IHostedService
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private Task[]? _backgroundTasks;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _backgroundTasks = backgroundServices.Select(x => x.ExecuteAsync(_cts.Token)).ToArray();
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            await _cts.CancelAsync();
            await Task.WhenAll(_backgroundTasks!);
        }
    }
}
