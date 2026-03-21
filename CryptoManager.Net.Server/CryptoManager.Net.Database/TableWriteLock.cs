namespace CryptoManager.Net.Database
{
    /// <summary>
    /// Provides named semaphores for serializing bulk write operations.
    /// Supports compound keys (e.g. table + exchange) for per-exchange locking,
    /// allowing concurrent writes to different exchanges while preventing deadlocks
    /// within the same exchange.
    /// Register as a singleton in DI.
    /// </summary>
    public class TableWriteLock
    {
        private readonly Dictionary<string, SemaphoreSlim> _locks = new();
        private readonly object _gate = new();

        /// <summary>
        /// Gets a semaphore for the given table, optionally scoped to a specific key (e.g. exchange name).
        /// When a key is provided, different keys can proceed concurrently.
        /// </summary>
        public SemaphoreSlim For(string tableName, string? key = null)
        {
            var lockKey = key != null ? $"{tableName}:{key}" : tableName;
            lock (_gate)
            {
                if (_locks.TryGetValue(lockKey, out var semaphore)) 
                    return semaphore;
                
                semaphore = new SemaphoreSlim(1, 1);
                _locks[lockKey] = semaphore;
                return semaphore;
            }
        }
    }
}