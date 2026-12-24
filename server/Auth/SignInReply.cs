namespace DotWatcher.Server;

/// <summary>The reply every way of signing in ends with: a new access token, and the account it's for.</summary>
public sealed class SignInReply(SessionStore store, UserTokenAuth tokenAuth, FeatureFlags features, PaletteProvider palette)
{
    public AuthResponse For(UserAccount account, HttpRequest request)
    {
        var token = tokenAuth.CreateToken(account);
        var (email, emailConfirmed) = store.GetAccountEmail(account.Id);
        return new AuthResponse(
            token.Value,
            token.ExpiresAt,
            new AuthenticatedUser(account.Id, account.Username, account.DisplayName, features.ForUser(account.Id), new UserConfig(palette.For(request.Headers["X-App-Version"])),
                IsGuest: account.IsGuest, NeedsEmail: !account.IsGuest && !emailConfirmed, Email: email,
                Identities: Identities(account.Id)));
    }

    /// <summary>The providers linked to the account, or null (left out of the JSON) when there are none.</summary>
    public IReadOnlyList<string>? Identities(string userId) =>
        store.GetIdentityProviders(userId) is { Count: > 0 } providers ? providers : null;
}
