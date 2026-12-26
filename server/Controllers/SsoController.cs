using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// Sign in with Apple and Google (see .ai/plans/sso-sign-in.md). The client gets an ID token from the provider and
/// sends it here. Off until an admin switches on "sso"; a provider with no client id configured answers 404.
/// There's no lockout for bad tokens: they're signed, so they can't be guessed, and behind the front proxy every caller
/// can look like one address, so a lockout would let one person stop everyone signing in.
/// </summary>
[ApiController]
public class SsoController(
    SessionStore store,
    UserTokenAuth tokenAuth,
    FeatureFlags features,
    IdTokenVerifier verifier,
    IAppleTokens apple,
    SignInReply reply,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>
    /// The providers to show buttons for, before anyone has signed in: the ones this server is set up for, or none
    /// while the "sso" switch is off.
    /// </summary>
    [HttpGet("/auth/providers")]
    [ProducesResponseType(typeof(SsoProvidersResponse), StatusCodes.Status200OK)]
    public IActionResult GetProviders() =>
        Ok(new SsoProvidersResponse(features.IsOn(Features.Sso) ? SsoProviders.All.Where(verifier.IsConfigured).ToList() : []));

    /// <summary>Signs in with Apple, making an account the first time. See <see cref="SignInWithGoogle"/>.</summary>
    [HttpPost("/auth/apple")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SignInWithApple([FromBody] SsoRequest? request, CancellationToken cancellationToken) =>
        SignInAsync(SsoProviders.Apple, request, cancellationToken);

    /// <summary>
    /// Signs in with Google, making an account the first time. A new person gets 409 "needs_initials" with nothing made
    /// until the call is repeated with their initials; <c>existingAccount</c> in that reply means an account already has
    /// their address, so the client should offer signing in to it first.
    /// </summary>
    [HttpPost("/auth/google")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SignInWithGoogle([FromBody] SsoRequest? request, CancellationToken cancellationToken) =>
        SignInAsync(SsoProviders.Google, request, cancellationToken);

    /// <summary>
    /// A guest makes a full account with Apple or Google instead of a password. The account id stays the same, so their
    /// group and what they sent stay theirs. Returns a new token.
    /// </summary>
    [HttpPost("/me/account/{provider}")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> MakeAccount(string provider, [FromBody] SsoRequest? request, CancellationToken cancellationToken)
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (Refusal(provider) is { } refused)
            return refused;

        if (!user.IsGuest || user.IsBot)
            return NotGuest();

        var displayName = request?.DisplayName?.Trim() ?? "";
        if (displayName.Length is < 1 or > 80)
            return BadDisplayName();

        var (outcome, identity) = await verifier.VerifyAsync(provider, request?.IdToken, cancellationToken);
        if (outcome != IdTokenOutcome.Valid)
            return BadTokenWhileSignedIn(outcome);

        var (upgrade, account) = store.UpgradeGuestWithIdentity(user.UserId, identity!, displayName, timeProvider.GetUtcNow());
        switch (upgrade)
        {
            case GuestUpgradeOutcome.Taken: return IdentityInUse();
            case GuestUpgradeOutcome.NotGuest: return NotGuest();
        }

        await KeepAppleGrantAsync(identity!, request?.AuthorizationCode, cancellationToken);
        return Ok(reply.For(account!, Request));
    }

    /// <summary>
    /// Adds Apple or Google to the caller's account, so they can sign in with it. Nothing about the account changes,
    /// except that an address the provider vouches for is confirmed if the account had it unconfirmed, or had none.
    /// </summary>
    [HttpPost("/me/identities/{provider}")]
    [ProducesResponseType(typeof(IdentitiesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Link(string provider, [FromBody] SsoRequest? request, CancellationToken cancellationToken)
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (Refusal(provider) is { } refused)
            return refused;

        if (user.IsGuest || user.IsBot)
            return Conflict(new { error = "Make an account first.", reason = "guest" });

        var (outcome, identity) = await verifier.VerifyAsync(provider, request?.IdToken, cancellationToken);
        if (outcome != IdTokenOutcome.Valid)
            return BadTokenWhileSignedIn(outcome);

        if (store.LinkIdentity(user.UserId, identity!, timeProvider.GetUtcNow()) == IdentityLinkOutcome.OnAnotherAccount)
            return IdentityInUse();

        await KeepAppleGrantAsync(identity!, request?.AuthorizationCode, cancellationToken);
        return Ok(new IdentitiesResponse(store.GetIdentityProviders(user.UserId)));
    }

    /// <summary>
    /// Removes Apple or Google from the caller's account. Refused (409 "only_sign_in") when it's the only way in.
    /// Works while the "sso" switch is off too.
    /// </summary>
    [HttpDelete("/me/identities/{provider}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Unlink(string provider)
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        var (outcome, grants) = store.UnlinkIdentity(user.UserId, provider);
        switch (outcome)
        {
            case IdentityUnlinkOutcome.NotLinked:
                return NotFound(new { error = "That isn't linked to this account." });
            case IdentityUnlinkOutcome.OnlySignIn:
                return Conflict(new { error = "This is the only way to sign in to this account. Set a password first.", reason = "only_sign_in" });
        }

        foreach (var grant in grants)
            await apple.RevokeAsync(grant);
        return NoContent();
    }

    private async Task<IActionResult> SignInAsync(string provider, SsoRequest? request, CancellationToken cancellationToken)
    {
        HttpContext.Items["Log:SsoProvider"] = provider;

        if (Refusal(provider) is { } refused)
            return refused;

        var (outcome, verified) = await verifier.VerifyAsync(provider, request?.IdToken, cancellationToken);
        if (outcome == IdTokenOutcome.ProviderUnavailable)
            return ProviderUnavailable();
        if (outcome != IdTokenOutcome.Valid)
            return Unauthorized();

        var identity = verified!;
        var now = timeProvider.GetUtcNow();
        var result = "signed_in";
        var account = store.GetUserByIdentity(provider, identity.Subject);

        // Their own account by email, only when both sides have proved the address: the account's owner opened our
        // link, and the provider can vouch for it. An unconfirmed address, or a username, proves nothing: anyone could
        // have signed up with it and be waiting for its real owner to join them.
        if (account is null && identity.EmailIsProven && store.GetUserByConfirmedEmail(identity.Email!) is { } byEmail)
        {
            // Another call for the same person may have linked it elsewhere in the meantime; whoever has it, wins.
            account = store.LinkIdentity(byEmail.Id, identity, now) == IdentityLinkOutcome.Linked
                ? byEmail
                : store.GetUserByIdentity(provider, identity.Subject);
            result = "linked_by_email";
        }

        if (account is null)
        {
            // The delete-account page signs people in this way, and must never make an account just to delete it.
            if (request!.SignInOnly)
                return NotFound(new { error = "No account uses that sign-in.", reason = "no_account" });

            var displayName = request.DisplayName?.Trim() ?? "";
            if (displayName.Length == 0)
            {
                HttpContext.Items["Log:SsoResult"] = "needs_initials";
                return Conflict(new
                {
                    error = "Choose your initials.",
                    reason = "needs_initials",
                    existingAccount = identity.Email is not null && store.AnyAccountHasEmail(identity.Email),
                });
            }

            if (displayName.Length > 80)
                return BadDisplayName();

            account = store.CreateUserWithIdentity(identity, displayName, now);
            result = "registered";
        }

        HttpContext.Items["Log:SsoResult"] = result;
        HttpContext.Items["Log:LoginUserId"] = account.Id;
        HttpContext.Items["Log:Runner"] = account.DisplayName;
        await KeepAppleGrantAsync(identity, request!.AuthorizationCode, cancellationToken);
        return Ok(reply.For(account, Request));
    }

    /// <summary>
    /// Gets and keeps Apple's refresh token, the first time only, so it can be revoked when the account is deleted. If
    /// it fails, the next sign-in tries again.
    /// </summary>
    private async Task KeepAppleGrantAsync(SsoIdentity identity, string? authorizationCode, CancellationToken cancellationToken)
    {
        if (identity.Provider != SsoProviders.Apple || string.IsNullOrWhiteSpace(authorizationCode) || !store.NeedsAppleGrant(identity.Subject))
            return;

        if (await apple.ExchangeAsync(identity.ClientId, authorizationCode, cancellationToken) is { Length: > 0 } refreshToken)
            store.SaveAppleGrant(identity.Subject, new AppleGrant(identity.ClientId, refreshToken));
    }

    /// <summary>Why this provider can't be used here at all, or null when it can.</summary>
    private IActionResult? Refusal(string provider)
    {
        if (!SsoProviders.All.Contains(provider) || !verifier.IsConfigured(provider))
            return NotFound();

        return features.IsOn(Features.Sso)
            ? null
            : StatusCode(StatusCodes.Status403Forbidden, new { error = "Signing in with Apple or Google isn't open yet.", reason = "sso_off" });
    }

    // Not a 401: the caller's own sign-in is fine, and the apps take a 401 to mean it has ended.
    private IActionResult BadTokenWhileSignedIn(IdTokenOutcome outcome) =>
        outcome == IdTokenOutcome.ProviderUnavailable
            ? ProviderUnavailable()
            : BadRequest(new { error = "That sign-in didn't work. Try again.", reason = "invalid_token" });

    private IActionResult ProviderUnavailable() =>
        StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "We couldn't check that sign-in. Try again in a little while.", reason = "provider_unavailable" });

    private IActionResult IdentityInUse() =>
        Conflict(new { error = "That sign-in is already on another DotWatcher account.", reason = "identity_in_use" });

    private IActionResult NotGuest() =>
        Conflict(new { error = "This account already has a sign-in.", reason = "not_guest" });

    private IActionResult BadDisplayName() =>
        BadRequest(new { error = "Display name must be 1-80 characters." });
}
