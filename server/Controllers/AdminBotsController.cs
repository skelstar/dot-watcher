using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// The admin page's Bots tab (see .ai/plans/bot-dot-army.md): send a bot on a run, see the bots and stop one. The
/// server only relays to the bot service, which does the validating and the running; with no service configured the
/// list says so and sending is refused.
/// </summary>
[ApiController]
public class AdminBotsController(BotServiceClient bots, BearerTokenAuth auth) : ControllerBase
{
    /// <summary>The service's bots, or <c>configured: false</c> when no service is set up.</summary>
    [HttpGet("/admin/bots")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (!bots.Configured)
            return Ok(new { configured = false, bots = Array.Empty<object>() });

        var (status, body) = await RelayAsync(HttpMethod.Get, "/bots", null, cancellationToken);
        return status == 200
            ? Content($$"""{"configured":true,"bots":{{body}}}""", "application/json")
            : Failed(status, body);
    }

    /// <summary>Starts a bot. The body is the service's instruction, passed on as it is.</summary>
    [HttpPost("/admin/bots")]
    public async Task<IActionResult> Start(CancellationToken cancellationToken)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (!bots.Configured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "The bot service isn't set up on this server." });

        using var reader = new StreamReader(Request.Body);
        var json = await reader.ReadToEndAsync(cancellationToken);
        var (status, body) = await RelayAsync(HttpMethod.Post, "/bots", json, cancellationToken);
        return Failed(status, body);
    }

    [HttpDelete("/admin/bots/{botId}")]
    public async Task<IActionResult> Stop(string botId, CancellationToken cancellationToken)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (!bots.Configured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "The bot service isn't set up on this server." });

        var (status, body) = await RelayAsync(HttpMethod.Delete, $"/bots/{Uri.EscapeDataString(botId)}", null, cancellationToken);
        return Failed(status, body);
    }

    private async Task<(int Status, string Body)> RelayAsync(
        HttpMethod method, string path, string? json, CancellationToken cancellationToken)
    {
        try
        {
            return await bots.SendAsync(method, path, json, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (StatusCodes.Status502BadGateway, """{"error":"Couldn't reach the bot service."}""");
        }
    }

    // The service's answer, status and body, as it gave it.
    private IActionResult Failed(int status, string body) =>
        new ContentResult { StatusCode = status, Content = body, ContentType = "application/json" };
}
