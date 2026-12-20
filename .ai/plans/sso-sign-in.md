# Sign in with Google and Apple

*DotWatcher plan, 20 December 2026. Status: not started.*

| Step | What | Branch | PR |
|---|---|---|---|
| 1 | Server: linked identities and `POST /auth/apple`, `POST /auth/google` | `sso-server` | |
| 2 | iPhone: Sign in with Apple and Google buttons | `sso-iphone` | |
| 3 | Link a provider to a signed-in account, and delete cleanly | `sso-link` | |
| 4 | Web: sign-in buttons (if the web client has sign-in) | `sso-web` | |

**Goal:** someone can create an account, or sign in, with one tap using their Apple or Google account. No email or
password to make up. Existing email-and-password accounts keep working, and can link a provider later.

Tick boxes as work lands. Build and test checks are left to CI (`AGENTS.md`). CI doesn't compile iOS on push, so run
the iOS preview workflow by hand.

## Scope

- **In:** Apple and Google, on iPhone (and web if it has sign-in).
- **Out:** Strava. A new Strava API app is limited to 10 connected athletes until Strava raises it, so it isn't worth
  building for yet. It also gives no email, so it can't be matched to an existing account. The identity table below
  is provider-agnostic, so Strava can be added later as a third `provider` value with its own OAuth code exchange.
- **Out:** Android (see "Open questions").
- **Why Apple too:** App Store guideline 4.8 requires Sign in with Apple when an app offers a third-party login such
  as Google. So the two ship together, or Google doesn't ship on iPhone.

## How it works today

- `AuthController` has `/auth/register`, `/auth/login`, `/auth/guest` and `/me/account`. Each ends in
  `ToResponse(account)`, which issues our own bearer token through `UserTokenAuth`.
- `UserAccount` is `Id`, `Username` (an email), `DisplayName` (2-letter initials), `PasswordHash`, `IsGuest`.
- The `users` table has `username UNIQUE NOT NULL` and `password_hash NOT NULL`.
- Guests have an empty hash and are refused by `/auth/login`.

The new endpoints only have to prove who the person is, find or make the account, and return the same `AuthResponse`.
Tokens, `/me`, crew, groups and the rest don't change.

## Design

### Linked identities

New table, made the same way as the others in `SessionStore`:

```sql
CREATE TABLE IF NOT EXISTS user_identities (
    provider          TEXT NOT NULL,      -- 'apple' | 'google'
    provider_user_id  TEXT NOT NULL,      -- the token's `sub`
    user_id           TEXT NOT NULL,
    email             TEXT,               -- as the provider gave it, for support; not used to sign in
    created_at        TEXT NOT NULL,
    PRIMARY KEY (provider, provider_user_id)
);
CREATE INDEX IF NOT EXISTS ix_user_identities_user ON user_identities(user_id);
```

Deleting an account deletes its identity rows (`DeleteUserAccount`).

### Accounts with no password

An account made by SSO has an empty `PasswordHash`, as a guest does. `/auth/login` must refuse it with the same 401
as a wrong password (no hint that it's an SSO account). Today it only checks `IsGuest`; add a check that the hash is
empty, so an empty hash can never verify.

`Username` stays the account's email, since it's the existing unique login identifier. Apple can hand over a private
relay address (`...@privaterelay.appleid.com`); that's fine, it's still unique and still reaches them.

### `POST /auth/apple` and `POST /auth/google`

Request: `{ "idToken": "...", "displayName": "AB" }`. Initials are only needed when the call may create an account.
The server:

1. **Verifies the ID token.** Signature against the provider's published keys (Apple: `appleid.apple.com/auth/keys`,
   Google: `www.googleapis.com/oauth2/v3/certs`), cached and refreshed on a miss. Checks `iss`, `exp`, and `aud`
   against our client id (config), so a token minted for another app is refused. Use `System.IdentityModel.Tokens.Jwt`
   with the provider's OpenID configuration; don't hand-roll JWT checks.
2. **Finds the account** by `(provider, sub)`. If found, signs in: returns `AuthResponse`.
3. **Otherwise matches an existing account by email**, but only when the provider says the email is verified
   (`email_verified` is true; Apple's is always verified). A match adds an identity row and signs in. This stops a
   person who made an email account and then taps Google ending up with two accounts.
4. **Otherwise creates the account**, if initials were sent. If not, replies `409 { reason: "needs_initials" }` with
   nothing created, and the phone shows the initials step and calls again. Initials follow the same rule as
   `/auth/register` (2 letters). Nothing is written until they're known, so a person who backs out leaves nothing.
5. Rate limits with the existing `AuthAttemptLimiter`, keyed by IP, so the endpoints can't be used to hammer the key
   fetch or guess at accounts.

Apple only sends the person's name and email on the *first* authorisation, and only to the app, not in the token's
later issues. The phone passes nothing but the ID token; the server takes the email from the token's claims (Apple
includes `email` in the ID token on every sign-in when the scope was requested). The name is never needed because
initials are asked for.

### A guest signing in

`POST /me/account` today turns a guest into a full account with an email and password. Add the same for a provider,
`POST /me/account/apple` and `/me/account/google`, which attach an identity to the *guest's* existing account (same
id, so their group and what they sent stay theirs) instead of creating a new one. If that identity already belongs to
another account, refuse with 409 rather than merge two accounts.

### Linking from the account sheet

A signed-in (non-guest) person can add Apple or Google from the account sheet, so a person who signed up with email
can move to one-tap later and doesn't end up with two accounts. `POST /me/identities/{provider}` with an ID token;
409 if that identity is already on another account. `DELETE /me/identities/{provider}` unlinks, refused if it is the
only way to sign in (no password and no other identity), so nobody locks themselves out.

## iPhone

- **Apple:** `SignInWithAppleButton` (AuthenticationServices), scopes `.email`. Needs the *Sign in with Apple*
  capability on the App ID and in the entitlements file. Sends `identityToken` to `/auth/apple`.
- **Google:** the `GoogleSignIn` Swift package (a new dependency), with an iOS OAuth client id and the reversed client
  id as a URL scheme in Info.plist. Sends the ID token to `/auth/google`.
- **Where:** on the welcome screen in `AuthSheet.swift`, below Sign in and Create, and on both forms. Use each
  provider's own button style; both have brand rules (Apple's is strict about wording and the logo).
- **Initials step:** when the server says `needs_initials`, push the existing `CodeBoxField` for initials, then call
  again with them. No email or password fields.
- **Account sheet:** shows "Signed in with Apple / Google", and Link / Unlink rows (step 3). A person with no password
  shouldn't see "change password" style options; today there are none, so nothing to hide yet.
- **Sign-in state:** `LocationManager` already has `signIn` and `register`; add `signInWithApple` and
  `signInWithGoogle` that store the returned token the same way.
- **Apple credential revoked:** if someone revokes the app in Apple ID settings, Apple posts a revocation
  notification. Out of scope for now beyond handling a 401 normally; revisit if it matters.

## Config and secrets

New server settings (environment, like the other secrets; nothing in the repo):

- `Auth__Apple__ClientIds`: the app's bundle id (the `aud` for native sign-in). A list, so the TestFlight and App
  Store builds, if they differ, both work.
- `Auth__Google__ClientIds`: the iOS OAuth client id (plus the web one if step 4 happens).

No client *secrets* are needed. Both flows send an ID token the phone obtained, and the server only verifies it
against public keys. That is the main reason these two are simpler than Strava.

When a client id is not configured, the endpoint replies 404, so a server without the settings behaves as it does
today. This also lets the server ship before the phone.

## Work outside the code

- Apple Developer: add *Sign in with Apple* to the app's App ID.
- Google Cloud: a project, the OAuth consent screen (publish it, or Google limits it to test users), and an iOS OAuth
  client for the bundle id.
- App Store: privacy answers (email address and user id collected for account creation) and the privacy policy page
  mention sign-in providers. Review notes should say how to test.
- Terms and privacy links on the welcome screen stay as they are.

## Feature switch

Behind a global `sso` feature switch (`FeatureFlags`), off by default, as `guest-join` is. The caller isn't signed in
when they sign in, so a per-user feature can't gate these endpoints; the switch is global, and the endpoints refuse
(403, `reason: "sso_off"`) while it is off. The phone shows the buttons only when the server says the switch is on
(how it learns that before sign-in is the open question below).

## Tests (run by CI)

Server tests in `tests/DotWatcher.Server.Tests`, using the existing `DotWatcherApiFactory`. Replace the key fetch with
a test key set the factory supplies, so tests sign their own tokens:

- A valid token creates an account and returns a working bearer token.
- A second sign-in with the same `sub` returns the same account.
- A bad signature, wrong `aud`, wrong `iss` and an expired token are each refused.
- A verified email matching an email account links to it; an unverified one does not.
- No initials on a new identity gives 409 `needs_initials` and creates nothing.
- `/auth/login` refuses an SSO account with its empty hash, however the password is sent.
- A guest upgrading by provider keeps its id and group membership.
- Linking an identity already on another account is refused; unlinking the last sign-in method is refused.
- Deleting the account removes its identity rows.

## Steps

### 1. Server

- [ ] `user_identities` table and store methods (find by identity, add, list, remove)
- [ ] ID-token verifier for Apple and Google, with cached keys
- [ ] `POST /auth/apple`, `POST /auth/google`
- [ ] Empty-hash refusal in `/auth/login`
- [ ] Guest upgrade by provider
- [ ] Delete identities with the account
- [ ] Config settings and the 404-when-unconfigured behaviour
- [ ] Tests above

### 2. iPhone

- [ ] Sign in with Apple capability and entitlement
- [ ] `GoogleSignIn` package, client id, URL scheme
- [ ] Buttons on the welcome screen and both forms
- [ ] Initials step
- [ ] `LocationManager` sign-in methods
- [ ] Preview screenshots in `DemoMode.swift` if the welcome screen is one of the demo scenes

### 3. Link and unlink

- [ ] `POST` and `DELETE /me/identities/{provider}`
- [ ] Account sheet rows
- [ ] Guest "Make an account" offers Apple and Google as well as email

### 4. Web

- [ ] Only if the web client has its own sign-in form today. Uses Google Identity Services and Sign in with Apple JS,
  each sending an ID token to the same endpoints. Needs a web client id and, for Apple, a Services ID and return URL.

## Open questions

- **Android:** `android-app.md` exists. Google Sign-In is native there (Credential Manager) and sends the same ID
  token, so the server needs no change, only an Android OAuth client id added to `Auth__Google__ClientIds`. Apple on
  Android is a web flow and probably not worth it. Do this as a later step if the Android app is in use.
- **Showing the buttons:** the welcome screen is shown before sign-in, so `/me` can't say whether `sso` is on. Either
  a small unauthenticated config endpoint (the guest-join switch may already have one to copy), or the buttons ship
  only in a TestFlight build first and the switch just guards the endpoints. Decide at step 1.
- **Email changes:** if someone changes their Google email, the identity (keyed on `sub`) still finds them. The
  account's `Username` is not updated automatically. Leave it, unless it causes support trouble.
- **Same Apple private-relay email on two devices:** not an issue, since Apple's `sub` is stable per app.
- **Strava later:** needs a provider-specific code exchange on the server (it has no ID token) and a client secret.
  Nothing here blocks it.
