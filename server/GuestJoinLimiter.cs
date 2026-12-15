using System.Collections.Concurrent;

namespace DotWatcher.Server;

/// <summary>
/// Limits how many guest accounts are made (see .ai/plans/scan-and-run.md), by caller address and by group. A race's
/// start can put 200 people on one Wi-Fi network, and behind the front proxy every caller can look like one address,
/// so the address limit is set well above that. Only new accounts count: a retry that finds its guest is never
/// refused. Fixed one-hour windows, in memory, per server process.
/// </summary>
public sealed class GuestJoinLimiter(TimeProvider timeProvider)
{
    public const int PerAddressPerHour = 600;
    public const int PerGroupPerHour = 1000;
    private const int MaxTrackedKeys = 10_000;

    private readonly Dictionary<string, Window> _addresses = new();
    private readonly Dictionary<string, Window> _groups = new();
    private readonly object _lock = new();

    /// <summary>Counts a new guest against both limits; false (and nothing counted) when either is used up.</summary>
    public bool TryAccept(string address, string sessionId)
    {
        var now = timeProvider.GetUtcNow();
        lock (_lock)
        {
            var byAddress = Current(_addresses, address, now);
            var byGroup = Current(_groups, sessionId, now);
            if (byAddress.Count >= PerAddressPerHour || byGroup.Count >= PerGroupPerHour)
                return false;

            _addresses[address] = byAddress with { Count = byAddress.Count + 1 };
            _groups[sessionId] = byGroup with { Count = byGroup.Count + 1 };
            return true;
        }
    }

    private static Window Current(Dictionary<string, Window> windows, string key, DateTimeOffset now)
    {
        if (windows.Count >= MaxTrackedKeys && !windows.ContainsKey(key))
            windows.Clear(); // a flood of keys can't grow this without bound

        return windows.TryGetValue(key, out var window) && now - window.Start < TimeSpan.FromHours(1)
            ? window
            : new Window(now, 0);
    }

    private sealed record Window(DateTimeOffset Start, int Count);
}
