using System.Security.Cryptography;
using System.Text;

namespace DotWatcher.Server;

/// <summary>
/// The single-use links the server emails (see .ai/plans/password-reset.md): confirm an email address, and later
/// reset a password. The link carries a random token after the #, so it never reaches a server log or another
/// site's referrer; only a hash of it is stored.
/// </summary>
public static class AccountLinks
{
    public const string ConfirmEmail = "confirm_email";

    /// <summary>How long a confirmation link works.</summary>
    public static readonly TimeSpan ConfirmEmailLifetime = TimeSpan.FromHours(24);

    /// <summary>Confirmation emails an account can ask for per hour.</summary>
    public const int ConfirmEmailPerAccountPerHour = 3;

    /// <summary>A new random token: 256 bits, URL-safe.</summary>
    public static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>What's stored for a token. A link can't be rebuilt from it.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The page the link opens: the web app's, with the token after the #.</summary>
    public static string ConfirmEmailUrl(IConfiguration configuration, string token) =>
        $"{WebBaseUrl(configuration)}/confirm-email#{token}";

    public static string WebBaseUrl(IConfiguration configuration) =>
        (configuration["Email:LinkBaseUrl"] is { Length: > 0 } url ? url : "https://dot-watcher.skelstar.io").TrimEnd('/');

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>The words of the emails the server sends. Plain and short, text plus a simple HTML version, no images.</summary>
public static class EmailTemplates
{
    public static EmailMessage ConfirmEmail(string to, string link)
    {
        const string subject = "Confirm your email for DotWatcher";
        var text =
            "Confirm this email address for your DotWatcher account, so you can reset your password if you ever forget it:\n\n" +
            $"{link}\n\n" +
            "The link works once, for 24 hours.\n\n" +
            "Didn't ask for this? Ignore this email and nothing changes.";
        var safe = System.Net.WebUtility.HtmlEncode(link);
        var html =
            "<p>Confirm this email address for your DotWatcher account, so you can reset your password if you ever forget it.</p>" +
            $"<p><a href=\"{safe}\">Confirm my email</a></p>" +
            "<p>The link works once, for 24 hours.</p>" +
            "<p>Didn't ask for this? Ignore this email and nothing changes.</p>";
        return new EmailMessage(to, subject, text, html, "confirm_email");
    }
}
