using System.Net.Http.Headers;
using System.Text;

namespace DotWatcher.Server;

/// <summary>
/// Passes the admin page's bot instructions on to the bot service (see .ai/plans/bot-dot-army.md, revision 6). The
/// server decides nothing: the body goes through as it came, and so does the service's answer. The service has no
/// public address; this is how an admin reaches it. Needs <c>Bots:ServiceUrl</c> and <c>Bots:ServiceToken</c>.
/// </summary>
public sealed class BotServiceClient(HttpClient http, IConfiguration configuration)
{
    private readonly string _token = configuration["Bots:ServiceToken"] ?? "";

    public bool Configured =>
        !string.IsNullOrWhiteSpace(configuration["Bots:ServiceUrl"]) && !string.IsNullOrWhiteSpace(_token);

    /// <summary>Sends a request to the service. Throws <see cref="HttpRequestException"/> when it can't be reached.</summary>
    public async Task<(int Status, string Body)> SendAsync(
        HttpMethod method, string path, string? json, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (json is not null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request, cancellationToken);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
