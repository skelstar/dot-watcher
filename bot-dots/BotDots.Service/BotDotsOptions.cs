namespace BotDots.Service;

/// <summary>Configuration, bound from the <c>BotDots</c> section (environment: <c>BotDots__ServiceToken</c> etc.).</summary>
public sealed class BotDotsOptions
{
    public const string SectionName = "BotDots";

    /// <summary>The DotWatcher server the bots join. There is only one environment, so this is production.</summary>
    public string ServerUrl { get; set; } = "http://localhost:8080";

    /// <summary>The server's <c>Bots:ServiceSecret</c>, sent as <c>X-Bot-Service-Secret</c> when a bot joins. Required.</summary>
    public string ServiceSecret { get; set; } = "";

    /// <summary>The bearer token callers of this service's own endpoint must send. Required.</summary>
    public string ServiceToken { get; set; } = "";

    /// <summary>Most bots running at once.</summary>
    public int MaxBots { get; set; } = 20;

    public int PostIntervalSeconds { get; set; } = 15;

    /// <summary>A bot joins this long before its start time. Not earlier: the server deletes a bot that sits quiet.</summary>
    public int JoinLeadSeconds { get; set; } = 60;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ServiceSecret))
            throw new InvalidOperationException("BotDots:ServiceSecret is not configured (set BotDots__ServiceSecret).");
        if (string.IsNullOrWhiteSpace(ServiceToken))
            throw new InvalidOperationException("BotDots:ServiceToken is not configured (set BotDots__ServiceToken).");
        if (MaxBots < 1 || PostIntervalSeconds < 1 || JoinLeadSeconds < 0)
            throw new InvalidOperationException("BotDots counts and intervals are out of range.");
    }
}
