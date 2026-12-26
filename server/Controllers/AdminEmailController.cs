using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// The admin page's Email tab (see .ai/plans/password-reset.md, step 1): whether email is set up, how many went this
/// month, the last failure, and a test email to check delivery before anything depends on it.
/// </summary>
[ApiController]
public class AdminEmailController(Mailer mailer, SessionStore store, BearerTokenAuth auth, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Whether email is set up, and this calendar month's (UTC) counts.</summary>
    [HttpGet("/admin/email")]
    public IActionResult Status()
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        var now = timeProvider.GetUtcNow();
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var stats = store.GetEmailSendStats(monthStart);
        return Ok(new
        {
            configured = mailer.Configured,
            from = mailer.From,
            sentThisMonth = stats.Sent,
            failedThisMonth = stats.Failed,
            lastFailure = stats.LastFailure,
        });
    }

    /// <summary>Sends a test email. While SES is in its sandbox, only to an address verified in SES.</summary>
    [HttpPost("/admin/email/test")]
    public async Task<IActionResult> SendTest([FromBody] TestEmailRequest? request, CancellationToken cancellationToken)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        var to = request?.To?.Trim();
        if (!EmailSettings.IsValidAddress(to))
            return BadRequest(new { error = "Enter an email address." });

        const string text =
            "This is a test email from the DotWatcher admin page.\n\nIf you can read this, the server can send email.";
        const string html =
            "<p>This is a test email from the DotWatcher admin page.</p><p>If you can read this, the server can send email.</p>";

        var error = await mailer.SendAsync(new EmailMessage(to!, "DotWatcher test email", text, html, "test"), cancellationToken);
        return error is null
            ? Ok(new { sent = true, loggedOnly = !mailer.Configured })
            : StatusCode(StatusCodes.Status502BadGateway, new { error });
    }
}

public sealed record TestEmailRequest(string? To);
