using System.Security.Cryptography;
using System.Text;

namespace DotWatcher.Server;

public enum BotServiceCheck
{
    /// <summary>The request doesn't claim to come from the bot service.</summary>
    NotBot,

    /// <summary>The request carries the bot service's secret.</summary>
    Accepted,

    /// <summary>The request claims to be the bot service but the secret is wrong, or none is configured.</summary>
    Refused,
}

/// <summary>
/// Tells the bot service (see .ai/plans/bot-dot-army.md, revision 6) from everyone else by a shared secret in the
/// <c>X-Bot-Service-Secret</c> header, compared with <c>Bots:ServiceSecret</c>. With no secret configured nothing
/// is ever accepted, so bot-dots are off until the secret is set.
/// </summary>
public sealed class BotServiceAuth(IConfiguration configuration)
{
    public const string Header = "X-Bot-Service-Secret";

    private readonly byte[] _secret = Encoding.UTF8.GetBytes(configuration["Bots:ServiceSecret"] ?? "");

    public BotServiceCheck Check(HttpRequest request)
    {
        if (!request.Headers.TryGetValue(Header, out var given))
            return BotServiceCheck.NotBot;

        if (_secret.Length == 0)
            return BotServiceCheck.Refused;

        return CryptographicOperations.FixedTimeEquals(_secret, Encoding.UTF8.GetBytes(given.ToString()))
            ? BotServiceCheck.Accepted
            : BotServiceCheck.Refused;
    }
}
