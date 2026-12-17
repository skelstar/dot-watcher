using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace BotDots.Service;

public enum StartOutcome { Started, AlreadyExists, AtCapacity }

public sealed record BotInfo(string BotId, string Status, string Detail, DateTimeOffset StartAt, DateTimeOffset EndsAt);

/// <summary>The bots this service is running, by the caller's botId.</summary>
public sealed class BotRegistry(IBotServer server, TimeProvider time, IOptions<BotDotsOptions> options, ILogger<BotRegistry> logger)
{
    /// <summary>How long a finished bot is still listed (and a repeat of its instruction still does nothing).</summary>
    private static readonly TimeSpan KeepFinished = TimeSpan.FromHours(1);

    private sealed record Entry(BotLife Life, RouteMovement Movement, CancellationTokenSource Cancel, DateTimeOffset MadeAt);

    private readonly ConcurrentDictionary<string, Entry> _bots = new();
    private readonly object _gate = new();

    /// <summary>Starts a bot. A repeat for a botId already here does nothing, so a caller can safely send twice.</summary>
    public StartOutcome Start(BotInstruction instruction, RouteMovement movement)
    {
        lock (_gate)
        {
            Prune();
            if (_bots.ContainsKey(instruction.BotId!))
                return StartOutcome.AlreadyExists;
            if (_bots.Values.Count(e => !e.Life.IsOver) >= options.Value.MaxBots)
                return StartOutcome.AtCapacity;

            var life = new BotLife(instruction, movement, server, time, options.Value);
            var cancel = new CancellationTokenSource();
            _bots[instruction.BotId!] = new Entry(life, movement, cancel, time.GetUtcNow());
            _ = Task.Run(async () =>
            {
                try { await life.RunAsync(cancel.Token); }
                catch (Exception ex) { logger.LogError(ex, "Bot {BotId} crashed", instruction.BotId); }
            });
            return StartOutcome.Started;
        }
    }

    /// <summary>Stops a bot, which leaves the map at once. False when there is no such bot.</summary>
    public bool Stop(string botId)
    {
        if (!_bots.TryGetValue(botId, out var entry))
            return false;

        entry.Cancel.Cancel();
        return true;
    }

    public IReadOnlyList<BotInfo> List() =>
        _bots.OrderBy(b => b.Value.MadeAt)
            .Select(b => new BotInfo(b.Key, b.Value.Life.Status.ToString(), b.Value.Life.Detail, b.Value.Movement.StartAt, b.Value.Movement.EndsAt))
            .ToList();

    private void Prune()
    {
        var cutoff = time.GetUtcNow() - KeepFinished;
        foreach (var (id, entry) in _bots)
        {
            if (entry.Life.IsOver && entry.MadeAt < cutoff && _bots.TryRemove(id, out var removed))
                removed.Cancel.Dispose();
        }
    }
}
