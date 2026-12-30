namespace DotWatcher.Server;

/// <summary>
/// Keeps the never-ending casual session from growing without bound: closes abandoned runs and
/// deletes positions and finished runs older than <c>Casual:RetentionDays</c> (default 7), and expired trip links. Also deletes
/// activity events after <c>Activity:RetentionDays</c> (30), finished sessions' positions and routes after
/// <c>Sessions:RetentionDays</c> (7, imported recordings are kept) and finished groups after
/// <c>Groups:RetentionDays</c> (7, counted from when the group was over). Staging
/// and Production both run it against the shared database; it is idempotent, so that is harmless.
/// </summary>
public sealed class CasualMaintenanceService(
    SessionStore store,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<CasualMaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                RunOnce();
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private void RunOnce()
    {
        try
        {
            // The casual session is shared by every account, and a build that predates the guard in
            // DeleteUserAccount could remove it; recreate it if so (a no-op otherwise).
            store.EnsureCasualSession();

            var retention = TimeSpan.FromDays(configuration.GetValue<double>("Casual:RetentionDays", 7));
            var (closedRuns, deletedPositions, deletedRuns) = store.PurgeCasualData(timeProvider.GetUtcNow(), retention);
            if (closedRuns + deletedPositions + deletedRuns > 0)
                logger.LogInformation(
                    "Casual maintenance closed {ClosedRuns} runs and deleted {DeletedPositions} positions and {DeletedRuns} runs",
                    closedRuns, deletedPositions, deletedRuns);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Casual maintenance failed");
        }

        // Activity events (the admin Activity tab) are kept on their own schedule, not the runs'.
        try
        {
            var activityRetention = TimeSpan.FromDays(configuration.GetValue<double>("Activity:RetentionDays", 30));
            var deleted = store.PurgeActivityEvents(timeProvider.GetUtcNow() - activityRetention);
            if (deleted > 0)
                logger.LogInformation("Activity maintenance deleted {DeletedActivityEvents} events", deleted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Activity maintenance failed");
        }

        // Before the groups below, which are only deleted once they hold no positions or route.
        try
        {
            var sessionRetention = TimeSpan.FromDays(configuration.GetValue<double>("Sessions:RetentionDays", 7));
            var (deletedPositions, deletedRoutes) = store.PurgeSessionData(timeProvider.GetUtcNow(), sessionRetention);
            if (deletedPositions + deletedRoutes > 0)
                logger.LogInformation(
                    "Session maintenance deleted {DeletedPositions} positions and {DeletedRoutes} routes",
                    deletedPositions, deletedRoutes);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Session maintenance failed");
        }

        // Server notifications go after Notifications:RetentionDays (7). They're only news for minutes, or until a group ends.
        try
        {
            var notificationRetention = TimeSpan.FromDays(configuration.GetValue<double>("Notifications:RetentionDays", 7));
            var deleted = store.PurgeNotifications(timeProvider.GetUtcNow() - notificationRetention);
            if (deleted > 0)
                logger.LogInformation("Notification maintenance deleted {DeletedNotifications} notifications", deleted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Notification maintenance failed");
        }

        // Guest accounts (see .ai/plans/scan-and-run.md, step 6) go, with all their data, 30 days after the last group
        // they joined ends. One who made a full account is no longer a guest.
        try
        {
            var deleted = store.PurgeExpiredGuests(timeProvider.GetUtcNow());
            if (deleted > 0)
                logger.LogInformation("Guest maintenance deleted {DeletedGuests} guest accounts", deleted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Guest maintenance failed");
        }

        // Bot-dots (see .ai/plans/bot-dot-army.md) go, with all their data, soon after they stop.
        try
        {
            var deleted = store.PurgeFinishedBots(timeProvider.GetUtcNow());
            if (deleted > 0)
                logger.LogInformation("Bot maintenance deleted {DeletedBots} bot-dot accounts", deleted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bot maintenance failed");
        }

        // Groups that are over (ended or past their end time) go after Groups:RetentionDays, as Go runs do.
        try
        {
            var groupRetention = TimeSpan.FromDays(configuration.GetValue<double>("Groups:RetentionDays", 7));
            var deleted = store.PurgeFinishedGroups(timeProvider.GetUtcNow(), groupRetention);
            if (deleted > 0)
                logger.LogInformation("Group maintenance deleted {DeletedGroups} finished groups", deleted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Group maintenance failed");
        }
    }
}
