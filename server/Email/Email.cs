using System.Net.Mail;
using Amazon;
using Amazon.Runtime;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;

namespace DotWatcher.Server;

// Sending email (see .ai/plans/password-reset.md, "Sending email"). Amazon SES when the server has a key, otherwise
// written to the log. Code that sends goes through Mailer, which notes every send so the admin page can count them
// and show the last failure. The recipient's address is never stored or logged in full.

/// <summary>One email. <paramref name="Kind"/> says what it is (test, reset, confirm_email...), for the counts.</summary>
public sealed record EmailMessage(string To, string Subject, string Text, string Html, string Kind);

public interface IEmailSender
{
    /// <summary>"ses", or "log" when email isn't set up.</summary>
    string Name { get; }

    /// <summary>True when it really sends.</summary>
    bool Configured { get; }

    /// <summary>The From address it sends with.</summary>
    string From { get; }

    /// <summary>Sends the email. Throws when it can't.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public static class EmailSettings
{
    public const string DefaultFrom = "DotWatcher <no-reply@skelstar.io>";
    public const string DefaultRegion = "ap-southeast-2";

    public static string From(IConfiguration configuration) =>
        configuration["Email:From"] is { Length: > 0 } from ? from : DefaultFrom;

    /// <summary>SES is used when the AWS key is set (AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY, from the server's secret).</summary>
    public static bool HasSesKey(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["AWS_ACCESS_KEY_ID"]) &&
        !string.IsNullOrWhiteSpace(configuration["AWS_SECRET_ACCESS_KEY"]);

    /// <summary>An ordinary address, as a person types it: no display name, no spaces.</summary>
    public static bool IsValidAddress(string? value) =>
        value is { Length: >= 3 and <= 254 } &&
        !value.Any(char.IsWhiteSpace) &&
        MailAddress.TryCreate(value, out var parsed) &&
        parsed.Address == value &&
        parsed.Host.Contains('.');

    /// <summary>The part after the @, for logs: enough to spot a pattern, not enough to name anyone.</summary>
    public static string DomainOf(string address) =>
        address.LastIndexOf('@') is var at and >= 0 ? address[(at + 1)..] : "?";
}

/// <summary>Sends through Amazon SES (the v2 API), with the send-only key from the server's secret.</summary>
public sealed class SesEmailSender : IEmailSender, IDisposable
{
    private readonly AmazonSimpleEmailServiceV2Client _client;
    private readonly string? _replyTo;

    public SesEmailSender(IConfiguration configuration)
    {
        From = EmailSettings.From(configuration);
        _replyTo = configuration["Email:ReplyTo"] is { Length: > 0 } replyTo ? replyTo : null;
        var region = configuration["AWS_REGION"] is { Length: > 0 } r ? r : EmailSettings.DefaultRegion;
        _client = new AmazonSimpleEmailServiceV2Client(
            new BasicAWSCredentials(configuration["AWS_ACCESS_KEY_ID"], configuration["AWS_SECRET_ACCESS_KEY"]),
            RegionEndpoint.GetBySystemName(region));
    }

    public string Name => "ses";
    public bool Configured => true;
    public string From { get; }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var request = new SendEmailRequest
        {
            FromEmailAddress = From,
            Destination = new Destination { ToAddresses = [message.To] },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = message.Subject, Charset = "UTF-8" },
                    Body = new Body
                    {
                        Text = new Content { Data = message.Text, Charset = "UTF-8" },
                        Html = new Content { Data = message.Html, Charset = "UTF-8" },
                    },
                },
            },
        };
        if (_replyTo is not null)
            request.ReplyToAddresses = [_replyTo];

        await _client.SendEmailAsync(request, cancellationToken);
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>
/// No AWS key: on a developer's machine (and in tests) the whole email goes to the log, so a link in it can be
/// followed. Anywhere else it fails, so a missing key shows up as failed sends rather than emails quietly lost.
/// </summary>
public sealed class LogEmailSender(IConfiguration configuration, IHostEnvironment environment, ILogger<LogEmailSender> logger) : IEmailSender
{
    public string Name => "log";
    public bool Configured => false;
    public string From { get; } = EmailSettings.From(configuration);

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("Email isn't set up on this server: there's no AWS key.");

        logger.LogInformation("Email not sent (no AWS key), logged instead. To: {To}. Subject: {Subject}.\n{Text}",
            message.To, message.Subject, message.Text);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The one way to send. Never throws for a failed send: it logs it, notes it for the admin page and returns false,
/// so the caller decides what the person sees.
/// </summary>
public sealed class Mailer(IEmailSender sender, SessionStore store, TimeProvider timeProvider, ILogger<Mailer> logger)
{
    private const int MaxStoredErrorLength = 500;

    public bool Configured => sender.Configured;
    public string From => sender.From;

    /// <summary>Sends it. Returns null when sent, else what went wrong.</summary>
    public async Task<string?> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        string? error = null;
        try
        {
            await sender.SendAsync(message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message.Length > MaxStoredErrorLength ? ex.Message[..MaxStoredErrorLength] : ex.Message;
            logger.LogError(ex, "Email failed: {Kind} to an address at {Domain}, via {Sender}",
                message.Kind, EmailSettings.DomainOf(message.To), sender.Name);
        }

        store.RecordEmailSend(message.Kind, sender.Name, error, timeProvider.GetUtcNow());
        return error;
    }
}
