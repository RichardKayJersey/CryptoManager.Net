namespace CryptoManager.Net.Database
{
    /// <summary>
    /// Provides named semaphores for serializing bulk write operations to specific tables.
    /// Register as a singleton in DI. Postgres INSERT ON CONFLICT and bulk UPDATE
    /// operations can deadlock when multiple concurrent writers target the same table.
    /// </summary>
    public class TableWriteLock
    {
        private readonly Dictionary<string, SemaphoreSlim> _locks = new();
        private readonly object _gate = new();

        public SemaphoreSlim For(string tableName)
        {
            lock (_gate)
            {
                if (!_locks.TryGetValue(tableName, out var semaphore))
                {
                    semaphore = new SemaphoreSlim(1, 1);
                    _locks[tableName] = semaphore;
                }
                return semaphore;
            }
        }
    }
}