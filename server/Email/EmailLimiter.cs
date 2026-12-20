using System.Collections.Concurrent;

namespace DotWatcher.Server;

/// <summary>
/// Limits how many emails the server sends for one key (an account, an address, a caller's IP), so the sign-in and
/// reset forms can't be used to flood someone's inbox or run up the SES bill (see .ai/plans/password-reset.md).
/// A fixed window per key, in memory, per server process. A call that's refused isn't counted.
/// </summary>
public sealed class EmailLimiter(TimeProvider timeProvider)
{
    private const int MaxTrackedKeys = 10_000;

    private readonly ConcurrentDictionary<string, Window> _windows = new();

    /// <summary>
    /// Counts one send for <paramref name="key"/>; false when it already had <paramref name="max"/> within
    /// <paramref name="window"/>. <paramref name="retryAfter"/> is how long until the window reopens.
    /// </summary>
    public bool TryAcquire(string key, int max, TimeSpan window, out TimeSpan retryAfter)
    {
        var now = timeProvider.GetUtcNow();
        retryAfter = TimeSpan.Zero;

        if (_windows.Count >= MaxTrackedKeys && !_windows.ContainsKey(key))
            _windows.Clear(); // a flood of keys can't grow this without bound

        var entry = _windows.GetOrAdd(key, _ => new Window(now));
        lock (entry)
        {
            if (now - entry.Start >= window)
            {
                entry.Start = now;
                entry.Count = 0;
            }

            if (entry.Count >= max)
            {
                retryAfter = entry.Start + window - now;
                return false;
            }

            entry.Count++;
            return true;
        }
    }

    private sealed class Window(DateTimeOffset start)
    {
        public DateTimeOffset Start = start;
        public int Count;
    }
}
