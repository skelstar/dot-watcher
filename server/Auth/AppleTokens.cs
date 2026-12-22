using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DotWatcher.Server;

/// <summary>What's kept so Apple can be told someone has deleted their account: the refresh token, and the client id it was made for.</summary>
public sealed record AppleGrant(string ClientId, string RefreshToken);

/// <summary>
/// Apple's token endpoints (see .ai/plans/sso-sign-in.md, "Deleting an account"). Apple requires an app with Sign in
/// with Apple to revoke its tokens when the account is deleted, which takes a refresh token got at sign-in. Neither
/// call throws: a failure is logged, and never stops someone signing in or deleting their account.
/// </summary>
public interface IAppleTokens
{
    /// <summary>Swaps the one-use code from a sign-in for a refresh token. Null when it couldn't, or no Apple key is set.</summary>
    Task<string?> ExchangeAsync(string clientId, string authorizationCode, CancellationToken cancellationToken);

    /// <summary>Tells Apple the app no longer has this person's sign-in.</summary>
    Task RevokeAsync(AppleGrant grant);
}

public sealed class AppleTokenClient(HttpClient http, IConfiguration configuration, ILogger<AppleTokenClient> logger) : IAppleTokens
{
    private const string Issuer = "https://appleid.apple.com";

    public async Task<string?> ExchangeAsync(string clientId, string authorizationCode, CancellationToken cancellationToken)
    {
        try
        {
            var body = await PostAsync("/auth/token", clientId, new()
            {
                ["grant_type"] = "authorization_code",
                ["code"] = authorizationCode,
            }, cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
                return null;

            using var json = JsonDocument.Parse(body);
            return json.RootElement.TryGetProperty("refresh_token", out var token) ? token.GetString() : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't get an Apple refresh token");
            return null;
        }
    }

    public async Task RevokeAsync(AppleGrant grant)
    {
        try
        {
            // Not tied to the request: the account is already gone, so this should finish even if the phone hangs up.
            await PostAsync("/auth/revoke", grant.ClientId, new()
            {
                ["token"] = grant.RefreshToken,
                ["token_type_hint"] = "refresh_token",
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't revoke an Apple token");
        }
    }

    /// <summary>The reply's body, or null when no key is set or Apple refused.</summary>
    private async Task<string?> PostAsync(
        string path, string clientId, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        if (ClientSecret(clientId) is not { } secret)
        {
            logger.LogWarning("Skipped Apple {Path}: Auth:Apple:TeamId, KeyId and PrivateKey aren't all set", path);
            return null;
        }

        form["client_id"] = clientId;
        form["client_secret"] = secret;
        using var response = await http.PostAsync(Issuer + path, new FormUrlEncodedContent(form), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
            return body;

        // An error reply only says what was wrong ({"error":"invalid_grant"}); it carries no token.
        logger.LogWarning("Apple {Path} answered {Status}: {Body}", path, (int)response.StatusCode, body.Length > 200 ? body[..200] : body);
        return null;
    }

    /// <summary>Apple's client secret: a short-lived token signed with our Sign in with Apple key.</summary>
    private string? ClientSecret(string clientId)
    {
        var teamId = configuration["Auth:Apple:TeamId"];
        var keyId = configuration["Auth:Apple:KeyId"];
        var privateKey = configuration["Auth:Apple:PrivateKey"];
        if (string.IsNullOrWhiteSpace(teamId) || string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(privateKey))
            return null;

        using var ecdsa = ECDsa.Create();
        // An .env file can't hold line breaks, so the .p8 file's may be written as \n.
        ecdsa.ImportFromPem(privateKey.Replace("\\n", "\n"));
        var key = new ECDsaSecurityKey(ecdsa)
        {
            KeyId = keyId,
            // The library would otherwise keep a signer that uses this key after it's disposed.
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
        };

        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = teamId,
            Audience = Issuer,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = clientId },
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha256),
        });
    }
}
