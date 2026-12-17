using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BotDots.Service;

public enum PostOutcome
{
    Ok,
    // 403: the casual run was closed (stopped, or abandoned). Start again and retry, as the apps do.
    NoRun,
    // 401: the account is gone (the server deletes a bot soon after it goes quiet). Stop.
    SignedOut,
    Failed,
}

/// <summary>The server as a bot uses it. A bot does what a guest phone does and nothing more.</summary>
public interface IBotServer
{
    /// <summary>Joins the group as a flagged guest. A token, or the reason it failed.</summary>
    Task<(string? Token, string? Error)> JoinAsync(BotInstruction instruction, CancellationToken cancellationToken);

    /// <summary>Starts (or continues) the guest's Go run; the session id to post to, or null.</summary>
    Task<string?> StartAsync(string token, CancellationToken cancellationToken);

    Task<PostOutcome> PostLocationAsync(
        string token,
        string sessionId,
        LatLon position,
        double heading,
        DateTimeOffset timestamp,
        DateTimeOffset nextExpectedAt,
        CancellationToken cancellationToken);

    Task StopAsync(string token, CancellationToken cancellationToken);
}

/// <summary>
/// The DotWatcher server, used exactly as a guest's phone uses it: <c>POST /auth/guest</c> (with the service's
/// secret, which is how the server knows it is a bot), <c>/casual/start</c>, <c>/location</c> and <c>/casual/stop</c>.
/// See .ai/plans/bot-dot-army.md, revision 6.
/// </summary>
public sealed class BotServerClient(HttpClient http, IOptions<BotDotsOptions> options) : IBotServer
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(string? Token, string? Error)> JoinAsync(BotInstruction instruction, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/guest")
        {
            Content = JsonContent.Create(new
            {
                inviteCode = instruction.JoinCode,
                initials = instruction.Initials,
                raceNumber = instruction.RaceNumber,
                name = instruction.Name,
                // A random id per join; the server makes one account per id.
                requestId = $"bot-{Guid.NewGuid():N}",
            }, options: Json),
        };
        request.Headers.Add("X-Bot-Service-Secret", options.Value.ServiceSecret);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return (null, $"The server refused the join ({(int)response.StatusCode}): {await ReasonAsync(response, cancellationToken)}");

            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Json, cancellationToken);
            return string.IsNullOrEmpty(auth?.AccessToken) ? (null, "The server's reply had no token.") : (auth.AccessToken, null);
        }
        catch (HttpRequestException ex)
        {
            return (null, $"Couldn't reach the server: {ex.Message}");
        }
    }

    public async Task<string?> StartAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            using var request = WithToken(HttpMethod.Post, "/casual/start", token);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            return (await response.Content.ReadFromJsonAsync<StartResponse>(Json, cancellationToken))?.SessionId;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    public async Task<PostOutcome> PostLocationAsync(
        string token,
        string sessionId,
        LatLon position,
        double heading,
        DateTimeOffset timestamp,
        DateTimeOffset nextExpectedAt,
        CancellationToken cancellationToken)
    {
        using var request = WithToken(HttpMethod.Post, "/location", token);
        request.Content = JsonContent.Create(new
        {
            sessionId,
            latitude = position.Lat,
            longitude = position.Lon,
            heading = Math.Round(Geo.NormalizeDegrees(heading)),
            timestamp,
            nextExpectedAt,
        }, options: Json);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => PostOutcome.Ok,
                HttpStatusCode.Forbidden => PostOutcome.NoRun,
                HttpStatusCode.Unauthorized => PostOutcome.SignedOut,
                _ => PostOutcome.Failed,
            };
        }
        catch (HttpRequestException)
        {
            return PostOutcome.Failed;
        }
    }

    public async Task StopAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            using var request = WithToken(HttpMethod.Post, "/casual/stop", token);
            using var _ = await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // The server deletes a quiet bot anyway.
        }
    }

    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(Json, cancellationToken);
            return doc.TryGetProperty("error", out var error) ? error.GetString() ?? "" : "";
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return "";
        }
    }

    private static HttpRequestMessage WithToken(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private sealed record AuthResponse(string AccessToken);

    private sealed record StartResponse(string SessionId, string RunId);
}
