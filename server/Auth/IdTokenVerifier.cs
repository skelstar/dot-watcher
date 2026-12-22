using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace DotWatcher.Server;

// Sign in with Apple and Google (see .ai/plans/sso-sign-in.md). The app or web page gets an ID token from the
// provider and sends it here; the server only checks it against the provider's published keys.

/// <summary>The sign-in providers, as they're named in URLs, the database and replies.</summary>
public static class SsoProviders
{
    public const string Apple = "apple";
    public const string Google = "google";

    public static readonly IReadOnlyList<string> All = [Apple, Google];
}

/// <summary>Who a checked ID token says the person is.</summary>
/// <param name="Provider">See <see cref="SsoProviders"/>.</param>
/// <param name="Subject">The provider's own id for them (<c>sub</c>). It never changes, unlike an email.</param>
/// <param name="ClientId">Which of our client ids the token was made for (<c>aud</c>).</param>
/// <param name="Email">Their address in lower case, when the provider says it was verified. Null otherwise.</param>
/// <param name="EmailIsProven">
/// The provider can vouch that the address is theirs today, so it can confirm an address or find an account by it.
/// False for a Google account on someone else's domain: Google checked the address once, when the account was made.
/// </param>
public sealed record SsoIdentity(string Provider, string Subject, string ClientId, string? Email, bool EmailIsProven);

public enum IdTokenOutcome { Valid, Invalid, ProviderUnavailable }

/// <summary>Where the providers' signing keys come from. Tests supply their own.</summary>
public interface ISsoKeys
{
    /// <summary>The provider's current signing keys. <paramref name="refresh"/> asks for a fresh copy, for a token signed with a key not seen before.</summary>
    Task<IEnumerable<SecurityKey>> GetAsync(string provider, bool refresh, CancellationToken cancellationToken);
}

/// <summary>
/// The keys each provider publishes, fetched through its OpenID configuration and cached. The library limits how often
/// a refresh really fetches, so a flood of bad tokens can't make the server hammer the provider.
/// </summary>
public sealed class PublishedSsoKeys : ISsoKeys
{
    private readonly Dictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> _managers = new()
    {
        [SsoProviders.Apple] = Manager("https://appleid.apple.com/.well-known/openid-configuration"),
        [SsoProviders.Google] = Manager("https://accounts.google.com/.well-known/openid-configuration"),
    };

    public async Task<IEnumerable<SecurityKey>> GetAsync(string provider, bool refresh, CancellationToken cancellationToken)
    {
        var manager = _managers[provider];
        if (refresh)
            manager.RequestRefresh();
        return (await manager.GetConfigurationAsync(cancellationToken)).SigningKeys;
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> Manager(string address) =>
        new(address, new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever());
}

/// <summary>Checks an ID token: signed by the provider, not expired, and made for one of our apps.</summary>
public sealed class IdTokenVerifier(IConfiguration configuration, ISsoKeys keys, ILogger<IdTokenVerifier> logger)
{
    // Real ones are around 1 KB.
    private const int MaxTokenLength = 8192;

    private static readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    /// <summary>Whether this server has a client id for the provider. Without one the provider isn't offered at all.</summary>
    public bool IsConfigured(string provider) => ClientIds(provider).Length > 0;

    public async Task<(IdTokenOutcome Outcome, SsoIdentity? Identity)> VerifyAsync(
        string provider, string? idToken, CancellationToken cancellationToken)
    {
        var clientIds = ClientIds(provider);
        if (clientIds.Length == 0 || string.IsNullOrWhiteSpace(idToken) || idToken.Length > MaxTokenLength)
            return (IdTokenOutcome.Invalid, null);

        TokenValidationResult result;
        try
        {
            result = await ValidateAsync(provider, idToken, clientIds, refresh: false, cancellationToken);
            // The provider may have started signing with a new key since we last looked.
            if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
                result = await ValidateAsync(provider, idToken, clientIds, refresh: true, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Couldn't get {Provider}'s signing keys", provider);
            return (IdTokenOutcome.ProviderUnavailable, null);
        }

        if (!result.IsValid || result.SecurityToken is not JsonWebToken token || string.IsNullOrWhiteSpace(token.Subject))
        {
            // The kind of failure only: the token itself is a credential.
            logger.LogInformation("Refused {Provider} ID token: {Reason}", provider, result.Exception?.GetType().Name ?? "no subject");
            return (IdTokenOutcome.Invalid, null);
        }

        return (IdTokenOutcome.Valid, ToIdentity(provider, token, clientIds));
    }

    private async Task<TokenValidationResult> ValidateAsync(
        string provider, string idToken, string[] clientIds, bool refresh, CancellationToken cancellationToken)
    {
        var signingKeys = await keys.GetAsync(provider, refresh, cancellationToken);
        return await _handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuers = Issuers(provider),
            ValidAudiences = clientIds,
            IssuerSigningKeys = signingKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        });
    }

    private static SsoIdentity ToIdentity(string provider, JsonWebToken token, string[] clientIds)
    {
        var email = Claim(token, "email")?.Trim().ToLowerInvariant();
        // Apple has sent this as the text "true" as well as a real true.
        var verified = string.Equals(Claim(token, "email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        if (!verified || !EmailSettings.IsValidAddress(email))
            email = null;

        // Google is the authority only for its own addresses and for Workspace domains, which it marks with "hd".
        var proven = email is not null &&
            (provider == SsoProviders.Apple
                || email.EndsWith("@gmail.com", StringComparison.Ordinal)
                || !string.IsNullOrWhiteSpace(Claim(token, "hd")));

        return new SsoIdentity(provider, token.Subject, token.Audiences.First(clientIds.Contains), email, proven);
    }

    private static string? Claim(JsonWebToken token, string name) =>
        token.TryGetClaim(name, out var claim) ? claim.Value : null;

    private static string[] Issuers(string provider) => provider switch
    {
        SsoProviders.Apple => ["https://appleid.apple.com"],
        SsoProviders.Google => ["https://accounts.google.com", "accounts.google.com"],
        _ => throw new ArgumentOutOfRangeException(nameof(provider)),
    };

    /// <summary><c>Auth:Apple:ClientIds</c> or <c>Auth:Google:ClientIds</c>: one, or several with commas between them.</summary>
    private string[] ClientIds(string provider)
    {
        var name = provider switch
        {
            SsoProviders.Apple => "Apple",
            SsoProviders.Google => "Google",
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
        return (configuration[$"Auth:{name}:ClientIds"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
