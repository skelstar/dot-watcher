using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

[ApiController]
public class AuthController(
    SessionStore store,
    UserTokenAuth tokenAuth,
    FeatureFlags features,
    PaletteProvider palette,
    AuthAttemptLimiter attemptLimiter,
    GuestJoinLimiter guestLimiter,
    BotServiceAuth botAuth,
    Mailer mailer,
    EmailLimiter emailLimiter,
    SignInReply reply,
    IAppleTokens apple,
    IConfiguration configuration,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Gets the caller's account, including the features it can use. Clients call this to pick up a newly granted feature without signing in again.</summary>
    [HttpGet("/me")]
    [ProducesResponseType(typeof(AuthenticatedUser), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetAccount()
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        var (email, emailConfirmed) = store.GetAccountEmail(user.UserId);
        return Ok(user with
        {
            Features = features.ForUser(user.UserId),
            Config = new UserConfig(palette.For(Request.Headers["X-App-Version"])),
            Alerts = store.WaitingAlertCount(user.UserId, timeProvider.GetUtcNow()),
            NeedsEmail = !user.IsGuest && !user.IsBot && !emailConfirmed,
            Email = email,
            Identities = reply.Identities(user.UserId),
        });
    }

    /// <summary>Creates a new account and returns an access token.</summary>
    [HttpPost("/auth/register")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult Register([FromBody] RegisterRequest? request)
    {
        if (request is null)
            return BadRequest(new { error = "Request body is required." });

        var username = NormalizeUsername(request.Username);
        var displayName = request.DisplayName?.Trim() ?? "";

        if (username is null)
            return BadRequest(new { error = "Username must be 3-64 characters." });

        if (IsReservedUsername(username))
            return BadRequest(new { error = "Choose another username." });

        if (request.Password is null || PasswordHasher.Clean(request.Password).Length < 8)
            return BadRequest(new { error = "Password must be at least 8 characters." });

        if (displayName.Length is < 1 or > 80)
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        var account = new UserAccount(
            Id: Guid.NewGuid().ToString("N"),
            Username: username,
            DisplayName: displayName,
            PasswordHash: PasswordHasher.Hash(PasswordHasher.Clean(request.Password)),
            // A username that is an email address is the address on file, but not confirmed until its owner opens the
            // link we send (see .ai/plans/password-reset.md). Any other username leaves the account without one.
            Email: EmailSettings.IsValidAddress(username) ? username : null);

        // Not an address someone else has already confirmed, or their sign-in by email would stop working.
        if (account.Email is not null && store.EmailConfirmedByAnother(account.Email, account.Id))
            return Conflict(new { error = "Username is already registered." });

        if (!store.CreateUser(account))
            return Conflict(new { error = "Username is already registered." });

        // Via the same "Log:" HttpContext.Items convention LocationsController/Login already use -
        // "Runner" is the summary logger's generic "who is this about" key (Program.cs), not
        // specific to the runner role, so a new account's display name still shows in the
        // request-log summary line, not just buried in the expanded properties.
        //
        // An account's DisplayName *is* a 2-letter initials tag by design (see AuthSheet.swift's
        // "Your initials" CodeBoxField, length: 2) - there's no separate "full name" concept
        // anywhere in this app, so Runner already is the initials and there's no separate field
        // for them. Username is the only other identifying string that actually differs; logged
        // separately so a real signup's chosen handle is visible, and so simulator-created accounts
        // ("sim-xxxxx", see tools/simulator/src/lib/dotwatcherApi.ts) are obviously test traffic
        // at a glance rather than looking like a real, oddly-named user.
        HttpContext.Items["Log:Runner"] = account.DisplayName;
        HttpContext.Items["Log:Username"] = account.Username;

        return Ok(ToResponse(account));
    }

    /// <summary>Exchanges credentials for an access token. Locks out after repeated failures.</summary>
    [HttpPost("/auth/login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult Login([FromBody] LoginRequest? request)
    {
        if (request is null)
            return BadRequest(new { error = "Request body is required." });

        // Sign in with the username, or with a confirmed email address, which can be longer than a username.
        var username = NormalizeLogin(request.Username);
        if (username is null || request.Password is null)
            return Unauthorized();

        // The request body is deliberately excluded from the response-summary log for /auth
        // paths (it carries the plaintext password), so the attempted username is surfaced here
        // instead - via the same "Log:" HttpContext.Items convention the summary logger reads.
        HttpContext.Items["Log:LoginUsername"] = username;

        var attemptKey = AuthAttemptLimiter.KeyFor(HttpContext, username);
        if (attemptLimiter.IsLocked(attemptKey, out var retryAfter))
        {
            HttpContext.Items["Log:LoginResult"] = "locked";
            Response.Headers["Retry-After"] = Math.Ceiling(retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many failed login attempts." });
        }

        var account = store.GetUserByLogin(username);
        if (!PasswordOpens(account, request.Password))
        {
            // The username's own account comes first, but it may only have been given this address: whoever confirmed it
            // (say, by signing in with Google) signs in with it too, using their own password.
            var byEmail = EmailSettings.IsValidAddress(username) ? store.GetUserByConfirmedEmail(username) : null;
            account = byEmail?.Id != account?.Id && PasswordOpens(byEmail, request.Password) ? byEmail : null;
        }

        if (account is null)
        {
            attemptLimiter.RecordFailure(attemptKey);
            HttpContext.Items["Log:LoginResult"] = "failed";
            return Unauthorized();
        }

        attemptLimiter.RecordSuccess(attemptKey);
        HttpContext.Items["Log:LoginResult"] = "success";
        HttpContext.Items["Log:LoginUserId"] = account.Id;
        // No bearer token yet on this request, so the summary logger can't tell who this is;
        // name the runner here, as registration does.
        HttpContext.Items["Log:Runner"] = account.DisplayName;
        return Ok(ToResponse(account));
    }

    /// <summary>
    /// Joins a group without an account (see .ai/plans/scan-and-run.md): makes a guest account and joins the group as
    /// a runner, in one step, and returns a token with the group. Only groups an admin marked as taking guests, and only
    /// while the guest-join switch is on. The phone sends a random request id per Join tap, so a retry (after a lost
    /// reply, say) gets the same account rather than a second one.
    /// </summary>
    [HttpPost("/auth/guest")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult JoinAsGuest([FromBody] GuestJoinRequest? request)
    {
        if (!features.IsOn(Features.GuestJoin))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Joining without an account isn't open yet.", reason = "guest_join_off" });

        // The bot service (see .ai/plans/bot-dot-army.md) joins as a guest too, and says so with its secret. A wrong
        // or unconfigured secret is refused, never quietly treated as an ordinary guest.
        var bot = botAuth.Check(Request);
        if (bot == BotServiceCheck.Refused)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Not allowed." });
        var isBot = bot == BotServiceCheck.Accepted;

        if (request is null)
            return BadRequest(new { error = "Request body is required." });

        if (!IsValidRequestId(request.RequestId))
            return BadRequest(new { error = "requestId must be 16-64 letters, digits or dashes." });

        // Only the bot service may join no group at all: a bot that just starts tracking, to be seen nearby.
        if (isBot && string.IsNullOrWhiteSpace(request.InviteCode))
            return JoinAsGrouplessBot(request);

        if (string.IsNullOrWhiteSpace(request.InviteCode))
            return NotFound(new { error = "Invite not found." });

        if (store.GetGuestJoinTarget(request.InviteCode, timeProvider.GetUtcNow()) is not { } target)
            return store.ResolveSessionCode(request.InviteCode) is { CanJoin: false }
                ? SessionCodeRefusal.WatchCodeCantJoin()
                : NotFound(new { error = "Invite not found." });

        if (!target.Open)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This group has ended and can no longer be joined." });

        if (!target.AllowGuests)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "This group needs an account to join.", reason = "guests_not_allowed" });

        // A retry of the same tap finds its account and is never limited; only new accounts count.
        var account = store.GetGuestByRequestId(request.RequestId!);

        // The label they're shown by: their number in a number group, else the initials they typed. Checked before an
        // account is made, so a refusal leaves nothing behind.
        var race = store.PrepareRaceJoin(target.SessionId, account?.Id, request.RaceNumber, request.Name);
        if (RaceJoinRefusal.For(race) is { } refused)
            return refused;

        string label;
        if (race.Outcome == RaceJoinOutcome.NotNumberGroup)
        {
            if (NormalizeGuestInitials(request.Initials) is not { } initials)
                return BadRequest(new { error = "Initials must be 1 or 2 letters." });
            label = initials;
        }
        else
        {
            label = race.Label!;
        }

        if (account is null)
        {
            var address = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!isBot && !guestLimiter.TryAccept(address, target.SessionId))
                return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many people are joining right now. Try again in a minute." });

            account = store.CreateGuest(request.RequestId!, label, isBot).Account;
        }

        (SessionMembership? membership, bool archived, bool blocked) joined;
        try
        {
            joined = store.JoinSessionByInvite(request.InviteCode, account.Id, label, "runner", race.Entry);
        }
        catch (Exception ex) when (RaceJoinRefusal.IsTakenRace(ex))
        {
            return RaceJoinRefusal.Taken(race.Entry?.Number);
        }
        var (membership, archived, _) = joined;
        if (archived)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This group has ended and can no longer be joined." });
        if (membership is null)
            return NotFound(new { error = "Invite not found." });

        HttpContext.Items["Log:Runner"] = account.DisplayName;
        HttpContext.Items["Log:Username"] = account.Username;
        HttpContext.Items["Log:Session"] = membership.SessionId;
        // Step 6: their account and data go 30 days after this group ends (or a later one they joined).
        // A bot is deleted soon after it stops instead (see SessionStore.PurgeFinishedBots).
        if (!isBot && membership.EndsAt is { } endsAt)
            store.KeepGuestUntilAfter(account.Id, DateTimeOffset.Parse(endsAt));

        var auth = ToResponse(account);
        return Ok(new
        {
            auth.AccessToken,
            auth.ExpiresAt,
            auth.User,
            Session = new
            {
                membership.SessionId,
                membership.SessionName,
                membership.InviteCode,
                membership.Role,
                membership.DisplayName,
                membership.OwnerDisplayName,
                membership.CreatedAt,
                membership.EndsAt,
                membership.IsOwner,
                membership.Visibility,
                membership.ShownBy,
                membership.RaceNumber,
                membership.WatchCode,
                Participants = store.GetSessionRunners(membership.SessionId, account.Id),
            },
        });
    }

    /// <summary>
    /// A guest makes a full account (see .ai/plans/scan-and-run.md, step 6): an email, a password and initials, as
    /// registering takes. The account id stays the same, so their group and what they sent stay theirs, and it's no
    /// longer deleted 30 days after the group. Returns a new token, with the new username and initials.
    /// </summary>
    [HttpPost("/me/account")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult MakeAccount([FromBody] RegisterRequest? request)
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!user.IsGuest)
            return Conflict(new { error = "This account already has a sign-in.", reason = "not_guest" });

        if (request is null)
            return BadRequest(new { error = "Request body is required." });

        var username = NormalizeUsername(request.Username);
        var displayName = request.DisplayName?.Trim() ?? "";

        if (username is null)
            return BadRequest(new { error = "Username must be 3-64 characters." });

        if (IsReservedUsername(username))
            return BadRequest(new { error = "Choose another username." });

        if (request.Password is null || PasswordHasher.Clean(request.Password).Length < 8)
            return BadRequest(new { error = "Password must be at least 8 characters." });

        if (displayName.Length is < 1 or > 80)
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        var email = EmailSettings.IsValidAddress(username) ? username : null;
        if (email is not null && store.EmailConfirmedByAnother(email, user.UserId))
            return Conflict(new { error = "Username is already registered." });

        return store.UpgradeGuest(user.UserId, username, displayName, PasswordHasher.Hash(PasswordHasher.Clean(request.Password)), email) switch
        {
            GuestUpgradeOutcome.Taken => Conflict(new { error = "Username is already registered." }),
            GuestUpgradeOutcome.NotGuest => Conflict(new { error = "This account already has a sign-in.", reason = "not_guest" }),
            _ => Ok(ToResponse(new UserAccount(user.UserId, username, displayName, PasswordHash: ""))),
        };
    }

    private IActionResult JoinAsGrouplessBot(GuestJoinRequest request)
    {
        var account = store.GetGuestByRequestId(request.RequestId!)
            ?? store.CreateGuest(request.RequestId!, NormalizeGuestInitials(request.Initials) ?? "BT", isBot: true).Account;

        HttpContext.Items["Log:Runner"] = account.DisplayName;
        HttpContext.Items["Log:Username"] = account.Username;

        var auth = ToResponse(account);
        return Ok(new { auth.AccessToken, auth.ExpiresAt, auth.User });
    }

    /// <summary>A guest's initials: 1 or 2 letters, in capitals. Null when it isn't.</summary>
    public static string? NormalizeGuestInitials(string? value)
    {
        var initials = value?.Trim().ToUpperInvariant();
        return initials is { Length: >= 1 and <= 2 } && initials.All(char.IsLetter) ? initials : null;
    }

    private static bool IsValidRequestId(string? value) =>
        value is { Length: >= 16 and <= 64 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>
    /// Adds an email address to the caller's account and sends a link to confirm it (see .ai/plans/password-reset.md).
    /// Until it's confirmed it can't sign in or be sent a reset link. A different address can't replace a confirmed one
    /// yet, and an address another account has confirmed is refused.
    /// </summary>
    [HttpPost("/me/email")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> AddEmail([FromBody] AddEmailRequest? request, CancellationToken cancellationToken)
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (user.IsGuest || user.IsBot)
            return Conflict(new { error = "Make an account first.", reason = "guest" });

        var email = request?.Email?.Trim().ToLowerInvariant();
        if (!EmailSettings.IsValidAddress(email))
            return BadRequest(new { error = "Enter a valid email address." });

        var (current, confirmed) = store.GetAccountEmail(user.UserId);
        if (confirmed)
        {
            return string.Equals(current, email, StringComparison.OrdinalIgnoreCase)
                ? Ok(new { email, confirmed = true })
                : Conflict(new { error = "This account already has a confirmed email.", reason = "email_already_set" });
        }

        // Every request counts, so this can't be used to flood an inbox or to test which addresses have accounts.
        if (!emailLimiter.TryAcquire($"confirm:{user.UserId}", AccountLinks.ConfirmEmailPerAccountPerHour, TimeSpan.FromHours(1), out var retryAfter))
        {
            Response.Headers["Retry-After"] = Math.Ceiling(retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many emails. Try again later." });
        }

        var now = timeProvider.GetUtcNow();
        var token = AccountLinks.NewToken();
        if (!store.StartEmailConfirmation(user.UserId, email!, AccountLinks.Hash(token), now, now + AccountLinks.ConfirmEmailLifetime))
            return Conflict(new { error = "Another account already uses that email address.", reason = "email_taken" });

        var failure = await mailer.SendAsync(EmailTemplates.ConfirmEmail(email!, AccountLinks.ConfirmEmailUrl(configuration, token)), cancellationToken);
        if (failure is not null)
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "We couldn't send the email. Try again in a little while." });

        return Ok(new { email, confirmed = false });
    }

    /// <summary>
    /// Uses the link from a confirmation email. Needs no sign-in: the link is opened in whatever browser the email is
    /// read in. An unknown, used, expired or replaced link all answer the same.
    /// </summary>
    [HttpPost("/auth/confirm-email")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult ConfirmEmail([FromBody] ConfirmEmailRequest? request)
    {
        var token = request?.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > 200)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This link has expired. Ask for a new one.", reason = "link_expired" });

        var (outcome, email) = store.ConfirmEmailLink(AccountLinks.Hash(token), timeProvider.GetUtcNow());
        return outcome switch
        {
            EmailConfirmOutcome.Confirmed => Ok(new { confirmed = true, email }),
            EmailConfirmOutcome.Taken => Conflict(new { error = "Another account already uses that email address.", reason = "email_taken" }),
            _ => StatusCode(StatusCodes.Status410Gone, new { error = "This link has expired. Ask for a new one.", reason = "link_expired" }),
        };
    }

    /// <summary>
    /// "I forgot my password" (see .ai/plans/password-reset.md): emails a reset link to a confirmed address. Always the
    /// same empty 202, whether or not an account has that address, so it can't be used to find out who's signed up. The
    /// email goes out after the reply, so how long it takes doesn't give the answer away either. Sends are limited per
    /// address and across the server; a refused request looks the same too.
    /// </summary>
    [HttpPost("/auth/password-reset")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult RequestPasswordReset([FromBody] PasswordResetRequest? request)
    {
        var email = request?.Email?.Trim().ToLowerInvariant();
        if (!EmailSettings.IsValidAddress(email))
            return BadRequest(new { error = "Enter your email address." });

        // Only a real send counts against a limit, so asking about addresses that have no account costs nothing and
        // can't be used to use up someone else's allowance.
        var account = store.GetUserByConfirmedEmail(email!);
        var hour = TimeSpan.FromHours(1);
        if (account is null
            || !emailLimiter.TryAcquire($"reset:{email}", AccountLinks.ResetPerAddressPerHour, hour, out _)
            || !emailLimiter.TryAcquire("reset:all", AccountLinks.ResetPerServerPerHour, hour, out _))
            return Accepted();

        var now = timeProvider.GetUtcNow();
        var token = AccountLinks.NewToken();
        store.StartPasswordReset(account.Id, email!, AccountLinks.SafeReturnTo(request!.ReturnTo), AccountLinks.Hash(token), now, now + AccountLinks.ResetLifetime);

        var message = EmailTemplates.ResetPassword(email!, AccountLinks.ResetPasswordUrl(configuration, token));
        Response.OnCompleted(() => mailer.SendAsync(message, CancellationToken.None));
        return Accepted();
    }

    /// <summary>
    /// Looks at the link from a reset email without using it: whether it would still work, and the address it was sent
    /// to, so the page can say so before asking for a password and a password manager can save the new one against the
    /// right account. The token is the proof; whoever holds it was sent that address in the email.
    /// </summary>
    [HttpPost("/auth/password-reset/check")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult CheckPasswordReset([FromBody] CheckPasswordResetRequest? request)
    {
        var token = request?.Token?.Trim();
        var email = string.IsNullOrEmpty(token) || token.Length > 200
            ? null
            : store.GetPasswordResetEmail(AccountLinks.Hash(token), timeProvider.GetUtcNow());

        return email is null
            ? StatusCode(StatusCodes.Status410Gone, new { error = "This link has expired. Ask for a new one.", reason = "link_expired" })
            : Ok(new { email });
    }

    /// <summary>
    /// Uses the link from a reset email: sets the new password, signs every other device out, clears the sign-in lockout
    /// and signs this one in, with the page to go back to. Needs no sign-in. An unknown, used, expired or replaced link
    /// all answer the same (410), and a password that's too short (400) doesn't use the link up.
    /// </summary>
    [HttpPost("/auth/password-reset/complete")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult CompletePasswordReset([FromBody] CompletePasswordResetRequest? request)
    {
        if (request?.Password is null || PasswordHasher.Clean(request.Password).Length < 8)
            return BadRequest(new { error = "Password must be at least 8 characters." });

        var token = request.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > 200)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This link has expired. Ask for a new one.", reason = "link_expired" });

        // Tokens are stamped with the real clock (UserTokenAuth), so the cut-off is too.
        var (outcome, account, returnTo, email) = store.CompletePasswordReset(
            AccountLinks.Hash(token), PasswordHasher.Hash(PasswordHasher.Clean(request.Password)), timeProvider.GetUtcNow(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (outcome != PasswordResetOutcome.Reset || account is null)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This link has expired. Ask for a new one.", reason = "link_expired" });

        // They've just proved the account is theirs, so don't make them wait out a lockout from earlier failures.
        attemptLimiter.ClearForUser(account.Username);
        attemptLimiter.ClearForUser(email!);

        var message = EmailTemplates.PasswordChanged(email!);
        Response.OnCompleted(() => mailer.SendAsync(message, CancellationToken.None));

        HttpContext.Items["Log:Runner"] = account.DisplayName;
        var auth = ToResponse(account);
        return Ok(new { auth.AccessToken, auth.ExpiresAt, auth.User, ReturnTo = returnTo });
    }

    /// <summary>Revokes the caller's current access token.</summary>
    [HttpPost("/auth/logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult Logout()
    {
        if (tokenAuth.TryAuthenticate(Request, out _, out var token))
            store.RevokeUserToken(token.TokenId, token.AcceptedUntil);

        return NoContent();
    }

    /// <summary>Permanently deletes the caller's account and any sessions it owns.</summary>
    [HttpDelete("/me")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeleteAccount()
    {
        if (!tokenAuth.TryAuthenticate(Request, out var user, out var token))
            return Unauthorized();

        var grants = store.GetAppleGrants(user.UserId);
        var deleted = store.DeleteUserAccount(user.UserId);
        store.RevokeUserToken(token.TokenId, token.AcceptedUntil);
        if (deleted)
        {
            foreach (var grant in grants)
                await apple.RevokeAsync(grant);
        }
        return NoContent();
    }

    /// <summary>
    /// Whether this password signs in to this account. Never for a guest, or for an account made with Apple or Google:
    /// neither has a password. Checked here rather than left to the empty hash.
    /// </summary>
    private static bool PasswordOpens(UserAccount? account, string password) =>
        account is { IsGuest: false, PasswordHash.Length: > 0 } && PasswordHasher.VerifyLenient(password, account.PasswordHash);

    /// <summary>The names the server makes up itself, for guests and for accounts made with Apple or Google.</summary>
    private static bool IsReservedUsername(string username) =>
        username.StartsWith("guest-", StringComparison.Ordinal) || username.StartsWith(SessionStore.SsoUsernamePrefix, StringComparison.Ordinal);

    private AuthResponse ToResponse(UserAccount account) => reply.For(account, Request);

    /// <summary>What's typed to sign in: a username (3-64) or an email address (up to 254), trimmed and in lower case.</summary>
    private static string? NormalizeLogin(string? value)
    {
        var login = value?.Trim().ToLowerInvariant();
        return login?.Length is >= 3 and <= 254 ? login : null;
    }

    private static string? NormalizeUsername(string? value)
    {
        var username = value?.Trim().ToLowerInvariant();
        if (username is null)
            return null;

        return username.Length is >= 3 and <= 64 ? username : null;
    }
}
