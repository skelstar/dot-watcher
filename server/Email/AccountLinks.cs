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
    public const string ResetPassword = "reset";

    /// <summary>How long a confirmation link works.</summary>
    public static readonly TimeSpan ConfirmEmailLifetime = TimeSpan.FromHours(24);

    /// <summary>Confirmation emails an account can ask for per hour.</summary>
    public const int ConfirmEmailPerAccountPerHour = 3;

    /// <summary>How long a reset link works.</summary>
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);

    /// <summary>Reset emails per address per hour.</summary>
    public const int ResetPerAddressPerHour = 3;

    /// <summary>
    /// Reset emails the server sends in an hour, in all. Behind the front proxy every caller can look like one address,
    /// so there's no per-address limit; this caps what the form can cost, and only real sends count against it.
    /// </summary>
    public const int ResetPerServerPerHour = 100;

    /// <summary>A new random token: 256 bits, URL-safe.</summary>
    public static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>What's stored for a token. A link can't be rebuilt from it.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The page the link opens: the web app's, with the token after the #.</summary>
    public static string ConfirmEmailUrl(IConfiguration configuration, string token) =>
        $"{WebBaseUrl(configuration)}/confirm-email#{token}";

    /// <summary>The page the reset link opens: the web app's, with the token after the #.</summary>
    public static string ResetPasswordUrl(IConfiguration configuration, string token) =>
        $"{WebBaseUrl(configuration)}/reset-password#{token}";

    /// <summary>
    /// The page to return to after a reset, only if it's a path on our own site: one leading /, no host, no scheme,
    /// nothing a browser could read as another address. Anything else is dropped (null), never an error.
    /// </summary>
    public static string? SafeReturnTo(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 200)
            return null;
        if (value[0] != '/' || (value.Length > 1 && (value[1] == '/' || value[1] == '\\')))
            return null;
        return value.Any(c => c == '\\' || char.IsControl(c) || char.IsWhiteSpace(c)) ? null : value;
    }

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

    public static EmailMessage ResetPassword(string to, string link)
    {
        const string subject = "Reset your DotWatcher password";
        var text =
            "Someone asked to reset the password for your DotWatcher account. To choose a new one:\n\n" +
            $"{link}\n\n" +
            "The link works once, for 1 hour.\n\n" +
            "Didn't ask for this? Ignore this email. Your password hasn't changed.";
        var safe = System.Net.WebUtility.HtmlEncode(link);
        var html =
            "<p>Someone asked to reset the password for your DotWatcher account.</p>" +
            $"<p><a href=\"{safe}\">Choose a new password</a></p>" +
            "<p>The link works once, for 1 hour.</p>" +
            "<p>Didn't ask for this? Ignore this email. Your password hasn't changed.</p>";
        return new EmailMessage(to, subject, text, html, "reset_password");
    }

    public static EmailMessage PasswordChanged(string to)
    {
        const string subject = "Your DotWatcher password was changed";
        const string text =
            "The password for your DotWatcher account was just changed, and any other phones or browsers signed in to it were signed out.\n\n" +
            "If this was you, there's nothing to do. If it wasn't, reply to this email.";
        const string html =
            "<p>The password for your DotWatcher account was just changed, and any other phones or browsers signed in to it were signed out.</p>" +
            "<p>If this was you, there's nothing to do. If it wasn't, reply to this email.</p>";
        return new EmailMessage(to, subject, text, html, "password_changed");
    }
}
