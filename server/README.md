# Server

.NET 9 minimal API for Dot Watcher. Receives GPS positions from the iOS app and serves them to web viewers. Latest live positions are held in memory; incoming positions and uploaded recordings are persisted to SQLite so sessions can be replayed later.

---

## Table of contents

- [Application structure](#application-structure)
- [Prerequisites](#prerequisites)
- [Configuration](#configuration)
- [Running locally](#running-locally)
- [API](#api)
  - [Client compatibility (`X-Api-Version`)](#client-compatibility-x-api-version)
  - [`POST /location`](#post-location)
  - [`GET /locations/{sessionCode}`](#get-locationssessioncode)
  - [`GET /sessions`](#get-sessions)
  - [`GET /sessions/{sessionCode}/recording`](#get-sessionssessioncoderecording)
  - [`DELETE /sessions/{sessionCode}`](#delete-sessionssessioncode)
  - [`DELETE /me`](#delete-me)
  - [Crew (`/me/crew`, `/me/profile`)](#crew-mecrew-meprofile)
- [Deployment](#deployment-tatooine--home-k3s-cluster)
- [Notes](#notes)

---

## Application structure

```text
	                       +-----------------------+
	                       |      iOS tracker      |
	                       |  POST /location       |
	                       |  User token auth      |
                       +-----------+-----------+
                                   |
                                   v
+----------------------+   +-------+--------+   +----------------------+
| Web viewer / browser |-->| ASP.NET Core   |-->| SessionStore         |
|                      |   | controllers    |   |                      |
| GET /locations/{id}  |   | Program.cs     |   | In-memory live state |
| GET /locations/{id}  |   | Controllers/*  |   | SQLite recordings    |
| GET /.../recording   |   | CORS enabled   |   | Users + membership   |
+----------+-----------+   +-------+--------+   +----------+-----------+
           ^                       |                       ^
           |                                               |
           |              +---------------------+          |
           +--------------| Legacy migration    |----------+
                          | recordings/*.ndjson |
                          | imported on startup |
                          +---------------------+
```

`Program.cs` wires startup, CORS, controller routing, logging, and startup migration. `Controllers/*.cs` owns the HTTP endpoints. `Stores/SessionStore.cs` owns both the current in-memory session positions and the SQLite-backed recording history.

---

## Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- [Docker](https://www.docker.com/) — runs the local Postgres instance (see [Local Postgres](#local-postgres)) that both `dotnet run` and `dotnet test` depend on.

---

## Configuration

| Key | Default | Description |
| --- | --- | --- |
| `BearerToken` | *(required)* | Token used to authenticate protected write/delete endpoints and admin/debug reads |
| `JwtSigningKey` | *(required)* | HMAC signing key for user access tokens. Use a high-entropy secret of at least 32 bytes |
| `JwtIssuer` | `dot-watcher` | Issuer claim used for local user access tokens |
| `JwtAudience` | `dot-watcher` | Audience claim used for local user access tokens |
| `JwtAccessTokenMinutes` | `60` | User access token lifetime in minutes, clamped to 1-1440 |
| `JwtClockSkewSeconds` | `60` | Clock skew allowed while validating user access tokens, clamped to 0-300 |
| `AuthMaxFailedAttempts` | `5` | Failed login attempts allowed per username/IP before temporary lockout |
| `AuthLockoutMinutes` | `15` | Temporary login lockout duration after repeated failures |
| `AuthAttemptWindowMinutes` | `15` | Idle failed-login attempt window lifetime before process-local limiter state is pruned |
| `AuthMaxTrackedAttempts` | `10000` | Maximum username/IP failed-login keys retained by the process-local limiter |
| `ConnectionString` | *(required)* | Npgsql connection string for the shared Postgres database — see [Local Postgres](#local-postgres) |
| `RecordingsPath` | `recordings` | Directory scanned on startup for legacy NDJSON recordings to import |
| `Sessions:RetentionDays` | `7` | Days after a session is over before its positions and route are deleted. Imported recordings are never deleted |
| `MinimumApiVersion` | `1` | Minimum `X-Api-Version` a client must send. See [Client compatibility](#client-compatibility-x-api-version) |

The server requires two separate secrets:

- `BearerToken` for admin/debug operations such as log access, upload/delete/merge, and full session listing.
- `JwtSigningKey` for signing app-user access tokens returned by register/login.

Set them via:

**Environment variable (recommended for production):**

```
BearerToken=your-secret-token
JwtSigningKey=your-long-random-jwt-signing-key
```

**`appsettings.Development.json` (local only — already set to `dev-token`):**

```json
{
  "BearerToken": "dev-token",
  "JwtSigningKey": "dev-jwt-signing-key-change-me-32-bytes"
}
```

The server will throw on startup if `BearerToken`, `JwtSigningKey`, or `ConnectionString` is not configured.

> Do not commit a production token to source control.

---

## Running locally

```bash
cd server
dotnet run
```

`dotnet run` picks up `Properties/launchSettings.json`, which sets `ASPNETCORE_ENVIRONMENT=Development` so that `appsettings.Development.json` (with `BearerToken: dev-token`) is loaded automatically.

In Development, Swagger UI is available at `/swagger` (and the raw spec at `/swagger/v1/swagger.json`) for exploring and trying endpoints. It's disabled outside Development (the deployed container doesn't set `ASPNETCORE_ENVIRONMENT`, so it defaults to Production).

The server starts on `http://localhost:5000` by default. Override the port:

```bash
dotnet run --urls "http://localhost:8080"
```

Or set `ASPNETCORE_URLS=http://localhost:8080` as an environment variable.

**Physical device testing:** When testing with an iOS device on the same WiFi network (using the `DotWatcher (Device Local)` Xcode scheme), the server must bind on all interfaces rather than just loopback. `start-local.ps1` does this; by hand:

```bash
dotnet run --urls "http://*:8080"
```

The device reaches the server via `http://jakkuu.local:8080`. If `dotnet run` picks up cached binaries after code changes, use `--no-incremental` to force a full rebuild:

```bash
dotnet build --no-incremental && dotnet run --no-build --urls "http://*:8080"
```

> If `launchSettings.json` is not present (e.g. after a manual copy), set the environment explicitly:
> ```powershell
> $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run
> ```

---

## Local Postgres

Staging and Production currently run as separate deployments with their own private database, which means a Staging user and a Production user can never share a session. The fix is a single shared Postgres database behind both, with Local, Staging, and Production all speaking the same engine. `SessionStore` now talks to Postgres directly via `Npgsql` (no SQLite/Postgres split to maintain) — see [`.ai/plans/shared-database-cutover.md`](../.ai/plans/shared-database-cutover.md) for the design of the remaining Staging/Production cutover, which hasn't happened yet.

Start local Postgres from the repo root:

```bash
docker compose up -d
```

This starts Postgres on `localhost:5432` (database `dotwatcher`, user `dotwatcher`, password `dotwatcher-dev` — local dev only, not used anywhere else). Data persists in a named Docker volume across restarts; run `docker compose down -v` to reset it. `appsettings.Development.json` already points `ConnectionString` at this instance, so `dotnet run` works as soon as the container is up.

**`dotnet test` requires this container running too** — unlike the old SQLite-backed tests, `tests/DotWatcher.Server.Tests/DotWatcherApiFactory.cs` connects to this same local Postgres instance (one Postgres schema created and dropped per test for isolation, rather than one temp file per test). Forgetting `docker compose up -d` turns every test into a connection-refused failure before the test body runs.

---

## API

The API routes are implemented as ASP.NET Core controllers under `Controllers/`. Routes use absolute attributes so existing client URIs remain unchanged.

### Client compatibility (`X-Api-Version`)

The iOS and web clients send an `X-Api-Version: <int>` header on every request — a small integer hardcoded in each client, bumped only when that client adopts a change that could break against an older/newer server (a renamed or removed field, a reinterpreted value or validation rule — not just an additive change). The server compares it against the configured `MinimumApiVersion` floor:

- Header missing, unparseable, or ≥ the floor → request proceeds normally.
- Header present and below the floor → `426 Upgrade Required` with `{ "error": "Please update the app to continue." }`, before the request reaches any controller.
- Requests authenticated with the admin `BearerToken` always bypass the check — admin/ops tooling (Bruno, the simulator, `live-run.sh`) has no independent release cadence and never sends this header.

The floor starts at `1` and both clients ship `1` today, so this is currently a no-op — nothing gets rejected until a future breaking change bumps the client constant and the server's `MinimumApiVersion` together. See `tests/DotWatcher.Server.Tests/ApiVersionGateTests.cs` for the exact behavior and `server/Program.cs` for the middleware.

On iOS, a `426` response shows a blocking "Update Required" screen (`UpdateRequiredView.swift`) with no in-app fix except installing a newer build.

### `POST /location`

Receives a position update from a phone app.

**Auth:** User access token required. The authenticated user must be an `owner` or `runner` member of the session.

**Request body:**

```json
{
  "runnerName": "Alice",
  "sessionCode": "SUNSET23",
  "latitude": -41.17,
  "longitude": 174.7762,
  "heading": 270.5,
  "timestamp": "2024-11-15T09:23:45Z"
}
```

| Field         | Type   | Required | Description                                               |
| ------------- | ------ | -------- | --------------------------------------------------------- |
| `runnerName`  | string | Yes      | Display name shown on the map                             |
| `sessionCode` | string | Yes      | Session identifier shared with viewers                    |
| `latitude`    | number | Yes      | WGS84 latitude, `-90` to `90`                             |
| `longitude`   | number | Yes      | WGS84 longitude, `-180` to `180`                          |
| `heading`     | number | No       | Compass bearing 0–360°, true north. Omit when unavailable |
| `timestamp`   | string | Yes      | ISO 8601 UTC timestamp, using GPS capture time            |

Live posts and uploaded NDJSON recordings share the same payload validation. The server rejects missing/default timestamps, invalid session codes, empty stored runner names, non-finite coordinates, out-of-range coordinates, and out-of-range headings. For live posts, the server stores the authenticated member display name instead of trusting `runnerName`.

**Responses:**

| Status | Meaning |
| ------ | ------- |
| 200    | Position recorded |
| 400    | Invalid JSON, session code, or GPS payload |
| 401    | Missing or invalid user token |
| 403    | Authenticated user is not an owner/runner member |

On success, the body is:

```json
{
  "participants": ["Alice", "Bob"],
  "positions": [[{ "runnerName": "Alice", "latitude": -41.17, "longitude": 174.7762, "heading": 270.5, "timestamp": "2024-11-15T09:23:45Z" }]]
}
```

`participants` lists display names of active session members. `positions` carries each runner's latest position (same shape as `GET /locations/{sessionCode}`) so a client can render a map without a separate request.

---

### `GET /locations/{sessionCode}`

Returns the latest live position for every runner in a session. Called by the web viewer.

**Auth:** User access token required. The authenticated user must be a member of the session.

**Response body:**

Array of arrays — one inner array per runner, each containing that runner's latest live position.

```json
[
  [
    {
      "runnerName": "Alice",
      "latitude": -33.8688,
      "longitude": 151.2093,
      "heading": 270.5,
      "timestamp": "2024-11-15T09:23:45Z"
    }
  ],
  [
    {
      "runnerName": "Bob",
      "latitude": -33.8695,
      "longitude": 151.2101,
      "heading": null,
      "timestamp": "2024-11-15T09:23:30Z"
    }
  ]
]
```

Returns `200 []` only when the authenticated user is a member of the session and no live positions are currently available. Unknown session codes and valid-shaped codes without membership return `403` so callers cannot use this endpoint to enumerate sessions.

**Responses:**

| Status | Meaning                      |
| ------ | ---------------------------- |
| 200    | Success for a session member (array may be empty) |
| 401    | Missing or invalid user token |
| 403    | Authenticated user is not a session member, including unknown/non-joinable codes |

---

### `POST /auth/register`

Creates a local app user account and returns a user access token.

**Auth:** None.

**Request body:**

```json
{
  "username": "alice",
  "password": "long-enough-password",
  "displayName": "Alice"
}
```

**Responses:** `200` with `{ "accessToken": "...", "expiresAt": "...", "user": { ... } }`, `400` for invalid input, `409` for an existing username.

---

### `POST /auth/login`

Authenticates a local app user and returns a user access token.

**Auth:** None.

**Request body:**

```json
{
  "username": "alice",
  "password": "long-enough-password"
}
```

`username` can also be a confirmed email address (up to 254 characters). The account with that username is tried first, then the one that has confirmed it as its email. An account made with Apple or Google has no password until one is set with a reset link, and gets `401` here.

**Responses:** `200` with `{ "accessToken": "...", "expiresAt": "...", "user": { ... } }`, `401` for invalid credentials, `429` with `Retry-After` after repeated failed login attempts.

---

### `GET /auth/providers`

The sign-in buttons to show before anyone has signed in: `{ "providers": ["apple", "google"] }`. Only the providers with a client id configured, and none while the `sso` switch is off.

**Auth:** None.

---

### `POST /auth/apple` and `POST /auth/google`

Signs in with an ID token the client got from the provider, making an account the first time. See `.ai/plans/sso-sign-in.md`.

**Auth:** None.

**Request body:** `{ "idToken": "...", "displayName": "AB", "authorizationCode": "...", "signInOnly": false }`

- `displayName` (initials) is only needed to make an account. Leave it out on the first call; the reply says when it's needed.
- `authorizationCode` is Apple's one-use code. Send it every time, so the server can revoke the sign-in when the account is deleted.
- `signInOnly` never makes an account, for the delete-account page.

An account is found by the provider's id for the person. The first time, it's also found by email, but only when the account has *confirmed* the address and the provider can vouch for it (Apple; Google for `@gmail.com` and Workspace addresses). New accounts get a made-up `sso-` username; show `email` instead.

**Responses:** `200` with the same reply as login, `400` for a bad display name, `401` for a token that isn't valid, `403` with `reason` `sso_off`, `404` when the provider isn't configured (or, with `reason` `no_account`, for `signInOnly`), `409` with `reason` `needs_initials` when they have no account yet (nothing is made; `existingAccount` is true when an account already has their address, so offer signing in to that first), `503` with `reason` `provider_unavailable` when the provider's keys couldn't be fetched.

---

### `POST /me/account/{provider}`

A guest makes a full account with `apple` or `google` instead of a password. Same body as above, with `displayName` required. Same account id, so their group and history stay theirs.

**Auth:** User access token required (a guest's).

**Responses:** `200` with a new token, as login. `400` (`reason` `invalid_token` for the provider's token), `401`, `403`, `404`, `503` as above. `409` with `reason` `identity_in_use` (it's on another account) or `not_guest`.

---

### `POST /me/identities/{provider}` and `DELETE /me/identities/{provider}`

Adds `apple` or `google` to the caller's account, or removes it. Adding one also confirms the address the provider vouches for, if the account has that address unconfirmed or has none.

**Auth:** User access token required (a guest gets `409`, `reason` `guest`).

**Request body (POST):** `{ "idToken": "...", "authorizationCode": "..." }`

**Responses:** `POST`: `200` with `{ "identities": ["apple", "google"] }`, `400` with `reason` `invalid_token`, `401`, `403`, `404`, `409` with `reason` `identity_in_use`, `503`. `DELETE`: `204`, `401`, `404` when it isn't linked, `409` with `reason` `only_sign_in` when the account has no password and no other provider.

---

### `GET /me`

Returns the caller's account (`userId`, `username`, `displayName`, `features`, `config`). Login and register return the same `user` object.

`needsEmail` (left out when false) is true for a full account with no confirmed email address, so it can't reset its password; `email` is the address on file, confirmed or not (left out when none). A username that is an email address is the address on file but isn't confirmed until its owner opens the link (so `needsEmail` is true and `email` is set); `POST /me/email` with that address sends the link. See `.ai/plans/password-reset.md`.

`identities` lists the providers linked to the account (`apple`, `google`), left out when there are none.

`config.palette` carries the start-screen colours (`version`, `goBg`, `goFg`, `goBar`, `altBg`, `altFg`, `accent`, `accentInk`, `screen`; optionally `goBorder`, `accentBorder`, `altBorder` and `smallBorder`, true or false, which say whether those tiles get an edge, left out to decide by contrast with the screen; each a `#rrggbb` string). It comes from the `Palette` section of `appsettings.json` and is omitted when that section is missing or invalid (a bad hex value or an unknown `Version` logs a warning at start-up and serves no palette). Clients treat a missing palette as "use the built-in colours". See `.ai/plans/remote-palette.md`.

**Auth:** User access token required.

**Responses:** `200` with the user, `401` for a missing or invalid token.

---

### `POST /me/email`

Adds an email address to the account and sends a link to confirm it. Until it's confirmed it can't sign in or be sent a reset link. Links work once, for 24 hours; asking again cancels the earlier one. Up to 3 an hour per account.

**Auth:** User access token required (a guest or bot gets `409`).

**Request body:** `{ "email": "alice@example.com" }`

**Responses:** `200` with `{ "email": "...", "confirmed": false }` (`true`, with nothing sent, when it's the address already confirmed), `400` for an invalid address, `401`, `409` with `reason` `email_taken` (another account has confirmed it), `email_already_set` (the account has a different confirmed one) or `guest`, `429` with `Retry-After`, `502` when the email couldn't be sent.

---

### `POST /auth/confirm-email`

Uses the link from a confirmation email: the address becomes the account's confirmed one. The link is `<web>/confirm-email#<token>`; the web page posts the token here.

**Auth:** None.

**Request body:** `{ "token": "..." }`

**Responses:** `200` with `{ "confirmed": true, "email": "..." }`, `409` with `reason` `email_taken` (another account confirmed it first), `410` with `reason` `link_expired` for a link that's unknown, used, expired or replaced.

---

### `POST /auth/password-reset`

"I forgot my password": emails a reset link (`<web>/reset-password#<token>`, works once, for 1 hour) to an address a full account has confirmed. The reply is always the same empty `202`, whether or not an account has that address, and the email goes out after the reply, so neither the answer nor how long it took says who's signed up. Asking again cancels the earlier link. At most 3 emails per address per hour and 100 across the server per hour; only real sends count, and a refused ask looks the same.

**Auth:** None.

**Request body:** `{ "email": "alice@example.com", "returnTo": "/code/ABC123" }`. `returnTo` is optional: a path on our own site (one leading `/`) to go back to after the new password is saved; anything else is dropped.

**Responses:** `202` with no body, `400` for something that isn't an email address.

---

### `POST /auth/password-reset/check`

Looks at the link from a reset email without using it, so the page can say a link has expired before asking for a new password, and show (and a password manager save against) the address.

**Auth:** None.

**Request body:** `{ "token": "..." }`

**Responses:** `200` with `{ "email": "alice@example.com" }` when the link would still work, `410` with `reason` `link_expired` when it's unknown, used, expired or replaced.

---

### `POST /auth/password-reset/complete`

Uses the link from a reset email: sets the new password, signs every other phone and browser out (their access tokens stop working), clears any sign-in lockout for the account, emails "your password was changed" and signs this one in.

**Auth:** None.

**Request body:** `{ "token": "...", "password": "at-least-8-characters" }`

**Responses:** `200` with `{ "accessToken": "...", "expiresAt": "...", "user": { ... }, "returnTo": "/code/ABC123" }` (`returnTo` null when none), `400` for a password under 8 characters (the link isn't used up), `410` with `reason` `link_expired` for a link that's unknown, used, expired or replaced.

---

### `POST /auth/logout`

Revokes the current user access token until its expiry time plus configured clock skew.

**Auth:** User access token required.

**Responses:** `204` after revocation, `401` for missing, invalid, expired, or already revoked tokens.

---

### `DELETE /me`

Deletes the authenticated app user account.

**Auth:** User access token required.

**Deletion behavior:**

- Removes the user account row and all session memberships for that user.
- Removes linked Apple and Google sign-ins, and revokes the Apple one with Apple. If Apple can't be reached the account is still deleted.
- Deletes sessions owned by the user, including their memberships, live state, and persisted location rows/recordings.
- Deletes persisted location rows written by that authenticated user in sessions owned by someone else.
- Invalidates outstanding user access tokens because token validation requires the account row to still exist.
- Historical rows without account attribution, admin-uploaded recordings, and operational logs may not be attributable to a user account and may require operator deletion.

**Responses:** `204` after deletion, `401` for missing, invalid, expired, revoked, or deleted-account tokens.

---

### `POST /sessions`

Creates a new app session for the authenticated user. The creator's own membership is stored with role `runner` (same as any other runner); they're recorded separately as the session's owner (`app_sessions.owner_user_id`), which is attribution only — it grants no extra permissions over other members.

**Auth:** User access token required.

**Request body:**

```json
{
  "sessionCode": "SUNSET23",
  "displayName": "Alice"
}
```

Both fields are optional. If `sessionCode` is omitted, the server generates one.

**Response body:**

```json
{
  "sessionCode": "SUNSET23",
  "inviteCode": "A1B2C3D4E5F6",
  "role": "runner",
  "displayName": "Alice"
}
```

---

### `POST /session-invites/{inviteCode}/join`

Joins the authenticated user to a session from an invite code. Invite codes are onboarding credentials only; ongoing access is based on stored membership.

**Auth:** User access token required.

**Request body:**

```json
{
  "displayName": "Alice",
  "role": "runner"
}
```

`role` is optional and caller-selected, not owner-granted: omitting it (or sending anything other than `"runner"`) joins as `viewer`; sending `"runner"` joins as `runner` outright. There is no owner-approval step and no separate endpoint to list or change another member's role.

**Responses:** `200` with the resulting membership, `400` for invalid display name, `401` for missing or invalid user token, `404` for an unknown invite code.

---

### `GET /me/sessions`

Returns the authenticated user's session memberships.

**Auth:** User access token required.

Clients should call this after sign-in and after create/join actions, then navigate to live or replay views only for sessions returned by this endpoint. A raw session code in the URL is an identifier; it is not proof of access.

---

### Crew (`/me/crew`, `/me/profile`)

A crew is the people you have chosen: mutual, and tied to your account (not a device or a session). The only way
to add someone is a **crew code** that person created and sent to you. Design: `.ai/plans/crew-management.md`.
Full request/response shapes are in `docs/api-reference.html`.

| Method | Path | Purpose |
|---|---|---|
| `GET` | `/me/crew` | Your crew (`userId`, `nickname`, `displayName`, `since`). Never includes usernames |
| `DELETE` | `/me/crew/{userId}` | Remove someone, for both of you, immediately |
| `POST` | `/me/crew/codes` | Create a one-time code (`code`, `expiresAt`) |
| `GET` | `/me/crew/codes` | Your unused, unexpired codes |
| `DELETE` | `/me/crew/codes/{code}` | Revoke one |
| `GET` | `/me/crew/codes/{code}` | Whose code is this? (for the confirm screen; adds no one) |
| `POST` | `/me/crew/codes/{code}/redeem` | Redeem: you and the owner become crew immediately |
| `GET` / `PUT` | `/me/profile` | The nickname your crew sees (1-30 characters, optional) |

**Auth:** User access token for all of them.

**Features.** Crew, casual (Go), events and groups are on for every signed-in account (a signed-out caller gets `401`)
and can't be switched off. Their names are still sent in `features` on `AuthenticatedUser`, for older phone builds. The
features still being tested are in `server/FeatureFlags.cs`:

- `tile-edit`, `map-pins` and `see-bots` are granted per account (`PUT /admin/users/{userId}/features`). Switching one
  off (`PUT /admin/features/{feature}`, admin bearer token, body `{ "enabled": false }`) takes it from every account and
  keeps the grants, so switching it on again restores them.
- `guest-join` and `sso` aren't granted: they are off for everyone until switched on the same way.

`GET /admin/features` lists these with their state, and the Features section of `/admin` toggles them. The state is a
row per feature in `feature_switches`, cached for about five seconds. History: `.ai/plans/crew-feature-flag.md`.

**Code rules.** 8 characters from `ABCDEFGHJKMNPQRSTUVWXYZ23456789` (no `0/O/1/I/L`), valid 24 hours, usable once.
If several people hold the same code the first to redeem wins; the claim is a single conditional `UPDATE`, so
simultaneous redemptions still produce exactly one winner. Everyone else gets the same `404` as for an unknown,
expired, used, malformed or blocked code. Redeeming your own code is a `400`; redeeming for someone who is already
crew succeeds and still uses the code up, so two people who swap codes aren't each left with an invite waiting. A user holds at most three live codes (a fourth retires the oldest).
Previews and redemptions are limited to 20 per user per hour (`429`). Crew is capped at 50 people (`409`).

**Blocking** removes the crew link, and `GET /me/crew` also hides blocked pairs at read time.

**Deploy note.** The crew tables' foreign keys cascade on purpose. Staging and Production share one database, and a
build that predates crew still does a plain `DELETE FROM users` when someone deletes their account; non-cascading
keys would make that fail for any user with crew data. Deploy this server to Production before shipping app builds
that use it.

---

### Notifications (`/me/alerts`)

The server decides which notifications a phone shows (see `.ai/plans/server-notifications.md`). There's no push
service. The Go `POST /location` reply, `GET /casual/live` and `GET /me` carry `alerts`, the number waiting, left out
when none. The phone then takes them and shows each as a local notification, using `id` as the notification's
identifier so it can't show twice. All need a user token.

| Method | Path | Does |
|--------|------|------|
| `POST` | `/me/alerts/take` | `{ alerts: [{ id, kind, title, body, tap, createdAt }] }`, oldest first, marked taken |
| `POST` | `/me/alerts/{id}/seen` | Body `{ "seen": "shown" }` or `"tapped"`; `204`, `404` if it isn't yours |
| `GET`, `PUT` | `/sessions/{id}/alert-on-join` | The organiser's "Get a notification when someone joins (in app)" for a group: `{ enabled }`. Owner only (`403`) |

`tap` is `go_map`, `group:{sessionId}`, `join:{sessionId}` or null (open the app). Kinds:

- `crew_joined`: "DW: Mia started tracking" when a crew member starts on Go, sent to their crew who are out (both with crew visibility on, not
  blocked). Not again about the same person within 30 minutes. Lasts 10 minutes.
- `group_joined`: someone joined a group whose organiser chose `alertOnJoin` (on `POST /sessions`, or the endpoint
  above). Several waiting joins come back as one: "Aroha and 2 others joined Hill reps". Lasts until the group ends.
- `group_nearby`: while out on Go, you walked into a group's join zone (the groups the nearby list would show you).
  Once per group; checked at most once a minute. Lasts 10 minutes.

Settings stay on the phone: it drops the kinds its person has switched off. `server-alerts` is in every account's
features, so a phone knows to take alerts here and stop working out crew alerts itself. Rows are deleted after
`Notifications:RetentionDays` (7).

---

### Go run replay (`/admin/casual/runs`)

Admin-only replay of casual ("Go") runs. Every position a run stores carries its run id, so a replay is exactly that
run's rows: the runner only, never crew or anonymous nearby dots. Runs and positions are deleted after
`Casual:RetentionDays` (default 7), so only recent runs can be replayed. All need the admin bearer token (`401`
otherwise). The web admin page's **Go runs** tab lists them and opens `/admin/go/{runId}` with the session map's player.

| Method | Path | What it does |
| --- | --- | --- |
| `GET` | `/admin/casual/runs?limit=` | Runs, newest first (default 200, max 1000): runner, `startedAt`/`endedAt`, `stoppedByUser`, `positionCount`, first/last position time |
| `GET` | `/admin/casual/runs/{runId}/recording/meta` | `{ runStartTimestamp, latestTimestamp }` like a session's; `404` if the run is gone |
| `GET` | `/admin/casual/runs/{runId}/recording?since=&until=` | The run's positions as recording NDJSON, windowed by the phone's `timestamp`; `X-Truncated: true` past 20,000 rows |

---

### Palette (`/admin/palettes`)

The start-screen palette comes back as `config.palette` on login, register and `GET /me`. Palettes are saved in the
database and **reach no phone until one is assigned to an app version**, so you can create and tweak them freely. All of
these need the admin bearer token (`401` otherwise).

| Method | Path | What it does |
| --- | --- | --- |
| `GET` | `/admin/palettes` | Every saved palette: `id`, `palette`, and `assignedTo` (the app versions it is assigned to) |
| `GET` | `/admin/palettes/{id}` | One palette (`404` if unknown) |
| `POST` | `/admin/palettes` | Save a new palette; `201` with its `id`. Serves nobody yet |
| `PUT` | `/admin/palettes/{id}` | Replace a palette (`404` if unknown) |
| `DELETE` | `/admin/palettes/{id}` | Delete it; `409` while it is assigned, `404` if unknown |
| `GET` | `/admin/palettes/assignments` | Which palette each app version gets |
| `PUT` | `/admin/palettes/assignments/{appVersion}` | Body `{ "paletteId": "..." }`; `404` if the palette does not exist |
| `DELETE` | `/admin/palettes/assignments/{appVersion}` | Stop giving a palette to that version (`404` if none) |

The body of `POST` and `PUT` is the eight colours plus `version` (camelCase JSON, validated like the `Palette` config
section: `#rrggbb` colours; contrast is not checked) and a required `name` (up to 30 characters). An
optional `label` (up to 32, for example `1.4`) is informational. Both are trimmed and returned in `config.palette`;
neither changes what is served. `version` is the schema version and stays `1`.

**Who gets which palette.** Palettes are assigned to a minor release such as `1.4`, or to `fallback`. Patch
versions such as `1.4.6` are refused (`400`), because the palette's name is shown on the phones as the release name,
and releases are named per minor version. (A token that is not a version number, like the Bruno run's `bruno-test`,
is also accepted.) Phones send `X-App-Version` (for example `1.4.6 (20)`); the part before the space is the phone's
version. A tag is the palette for that release's first build: `1.6` means 1.6.0, and a version holds one palette.
Versions compare number by number, so `1.10` is above `1.9`. A phone gets, in order: the palette tagged with exactly
its version (`1.6` for 1.6.0, or a test token), the palette with the lowest tag above its version (1.6.1 gets `1.7`,
and 1.5.3 gets `1.6`), the highest tag when the phone is newer than every tag, the palette assigned to `fallback`,
the `Palette` config section, then none (the built-in colours). So a phone can get a palette tagged for a later
release: every palette has to work on every app version. `fallback` is used only when no version is tagged. A phone
that sends no version header gets the highest tagged version's palette. Assignments and palettes are
cached for about five seconds. Apps pick the change up on their next launch or return to the front.

Editing a palette that is assigned changes what those phones get straight away. To stage a change, save it as a new
palette and assign it when ready. Staging and Production share the database, so assignments made on either apply to
both once both run this code.

### `GET /sessions`

Lists all session codes that have a recording on disk, ordered newest first. This is an admin/debug endpoint.

**Auth:** `Authorization: Bearer <token>` header required.

**Response body:**

```json
["SUNSET23", "HILLTOP01"]
```

**Responses:**

| Status | Meaning                         |
| ------ | ------------------------------- |
| 200    | Success (array may be empty)    |
| 401    | Missing or invalid bearer token |

---

### `GET /sessions/{sessionCode}/recording`

Downloads the full NDJSON recording for a session. Each line is one `LocationUpdate` JSON object in the order it was received.

**Auth:** Admin bearer token. The same goes for `GET /session-invites/{inviteCode}/recording` and `/recording/meta`.
Watchers get `GET /session-invites/{inviteCode}/locations` (live) and `/trail` (the last 30 minutes), both empty once
the session is over.

**Races have two codes** (Scan and Run, `.ai/plans/scan-and-run.md`, step 3). A group guests may join gets a separate
8-letter watch code. Its invite code (the join code, on the poster) still joins it and shows its details at
`GET /session-invites/{code}`, but `/locations`, `/trail`, `/route` and `/pins` refuse it with 403
`reason: join_code`. The watch code works for those routes and the details, but joining with it is refused with 403
`reason: watch_code`. The details say which with `canJoin` and `canWatch`, and members get `watchCode` with their
membership. A group without a watch code works as before. The admin recording routes take either code.
Admins make a race with `POST /admin/groups`, and replace a leaked code with `POST /admin/groups/{id}/codes/join` or
`/codes/watch`.

Admin recording uploads use the same `LocationUpdate` validation as live posts. The URL session code overrides any session code inside each NDJSON row, and failed validation preserves the previous recording.

**Response:** `application/x-ndjson` file download named `{sessionCode}.ndjson`.

```json
{"runnerName":"Alice","sessionCode":"SUNSET23","latitude":-33.868,"longitude":151.209,"heading":268.0,"timestamp":"2024-11-15T09:23:25Z"}
{"runnerName":"Alice","sessionCode":"SUNSET23","latitude":-33.8684,"longitude":151.2091,"heading":269.5,"timestamp":"2024-11-15T09:23:35Z"}
```

**Responses:**

| Status | Meaning |
| ------ | ------- |
| 200    | File download |
| 401    | Missing or invalid token |
| 404    | No recording exists for this session code |

---

### `DELETE /sessions/{sessionCode}`

Clears all position history for a session. Use this between runs.

**Auth:** `Authorization: Bearer <token>` header required.

**Responses:**

| Status | Meaning                            |
| ------ | ---------------------------------- |
| 204    | Session cleared (or did not exist) |
| 401    | Missing or invalid bearer token    |

---

## Deployment (Tatooine — home k3s cluster)

The server runs on Tatooine, a home lab k3s cluster. Deployments are managed via the `/deploy` skill in Claude Code, which builds a Docker image, pushes it to the local registry at `localhost:5000`, and applies k8s manifests.

- **URL:** `http://dot-watcher.skelstar.io/api`
- **Namespace:** `dot-watcher-server`
- **Image:** `localhost:5000/dot-watcher-server:latest`
- **Manifests:** `/home/skelstar/deployments/dot-watcher-server/k8s/manifests.yaml`

The server shares the hostname `dot-watcher.skelstar.io` with the client. Traefik routes `/api/*` requests here via a `StripPrefix` middleware, so the server still sees requests at `/location`, `/locations/{code}` etc. — no `/api` prefix in the code.

### Path-based routing

A `Middleware` resource in the manifest strips the `/api` prefix before forwarding to the pod:

```yaml
apiVersion: traefik.io/v1alpha1
kind: Middleware
metadata:
  name: strip-api-prefix
  namespace: dot-watcher-server
spec:
  stripPrefix:
    prefixes:
      - /api
```

Referenced from the `Ingress` via annotation:
```
traefik.ingress.kubernetes.io/router.middlewares: dot-watcher-server-strip-api-prefix@kubernetescrd
```

### First-time deploy

The `server/.deploy.yaml` at the root of this folder drives the deployment:

```yaml
name: dot-watcher-server
port: 8080
hostname: dot-watcher.skelstar.io
```

The `server/Dockerfile` is a two-stage build:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app
COPY . .
RUN dotnet publish -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /out .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "DotWatcher.Server.dll"]
```

Run in Claude Code:

```
/deploy https://github.com/skelstar/dot-watcher.git but just deploy the app from the /server folder
```

After the deploy completes, create the k8s secret for the admin bearer token and JWT signing key (the values live in `server/.env`, which is gitignored):

```bash
kubectl create secret generic dot-watcher-server-secrets \
  --from-env-file=server/.env \
  -n dot-watcher-server
```

Add the DNS record in Unifi (Settings → Routing → DNS):
`dot-watcher.skelstar.io → 192.168.1.71`

(This record is shared with the client — only one DNS entry needed for both.)

### Updating after code changes

Push changes to `main`, then run in Claude Code:

```
/deploy update dot-watcher-server
```

This re-clones the repo, rebuilds the image, pushes it to the local registry, and restarts the pod.

### Deploying a release

The iOS app in production points at this single server with no API versioning, so a breaking
change deployed here affects every shipped app install immediately — there's no way for users to
opt out or pin to an older server version. Keep changes additive (new fields, new endpoints)
whenever possible; anything that isn't should go out as a GitHub release deployed deliberately,
not on every push to `main`.

`server/scripts/deploy.sh` wraps the same build → push → restart steps as `/deploy update`, but
takes a git ref so you can deploy an exact tagged release instead of whatever's latest on `main`.
It must run **on Tatooine** (it builds against `localhost:5000` and uses the in-cluster `kubectl`
context) — SSH in first:

```bash
ssh <tatooine-host>
curl -sO https://raw.githubusercontent.com/skelstar/dot-watcher/main/server/scripts/deploy.sh
chmod +x deploy.sh
./deploy.sh v1.2.0   # or a branch/commit; defaults to main
```

There is no automatic trigger from GitHub — releases are cut and deployed as two deliberate,
separate steps, so a tagged release never rolls out to production before you've decided it should.

### Runtime secrets

`BearerToken` and `JwtSigningKey` are injected into the container via a k8s secret rather than committed to the repo. The secret is named `dot-watcher-server-secrets` in the `dot-watcher-server` namespace. To recreate it (e.g. after a namespace teardown):

```bash
kubectl create secret generic dot-watcher-server-secrets \
  --from-env-file=server/.env \
  -n dot-watcher-server
```

`server/.env` format:

```
BearerToken=your-secret-token
JwtSigningKey=your-long-random-jwt-signing-key
```

**Email.** The server sends email (password reset links, see [`.ai/plans/password-reset.md`](../.ai/plans/password-reset.md))
through Amazon SES when the secret also has the send-only IAM user's key:

```
AWS_ACCESS_KEY_ID=...
AWS_SECRET_ACCESS_KEY=...
AWS_REGION=ap-southeast-2
```

Optional: `Email__From` (default `DotWatcher <no-reply@skelstar.io>`), `Email__ReplyTo` and `Email__LinkBaseUrl` (the web app's address, default `https://dot-watcher.skelstar.io`, used for links in emails). With no key, email is
written to the log in Development and fails everywhere else, so a missing key shows as failed sends on the admin
page's Email tab, which also has a "Send test" button. Like `ConnectionString`, each key must be wired into the
Deployment's pod spec as a `secretKeyRef` env var, unless the Deployment uses `envFrom` for the whole secret.

**Sign in with Apple and Google** (see `.ai/plans/sso-sign-in.md`). Each provider is off until its client ids are set,
and both until the `sso` switch is on in the admin page:

```
Auth__Apple__ClientIds=the.app.bundle.id,the.web.services.id
Auth__Google__ClientIds=ios-client-id,web-client-id
Auth__Apple__TeamId=...
Auth__Apple__KeyId=...
Auth__Apple__PrivateKey=-----BEGIN PRIVATE KEY-----\n...\n-----END PRIVATE KEY-----
```

Client ids aren't secret; the private key (the `.p8` file, on one line with `\n` for its line breaks) is. Without the
last three, Apple sign-in works but can't be revoked when an account is deleted, which the App Store requires.

---

## Notes

- `tests/DotWatcher.Server.Tests/ContractTests.cs` locks the exact JSON field names of client-facing requests/responses by reading and writing raw JSON, not the shared C# record types. The rest of the test suite round-trips through those shared types, so a renamed property recompiles cleanly on both sides and passes silently — it only breaks real clients that hardcode the field name as a string. This file exists specifically to catch that.
- Restarting the server clears live session state (in-memory), but recordings in Postgres survive. They are deleted later, `Sessions:RetentionDays` after the session is over (imported recordings are kept). After a restart, admin-authenticated `GET /sessions` calls will still list past sessions and their recordings will still be downloadable.
- The `timestamp` field in a `POST /location` request should be the **GPS capture time**, not the time the request was sent. Phone apps record the timestamp when the position fix is taken; the POST may be delayed or retried. Storing the capture time means the viewer always reflects where runners actually were at a given moment.
- Full position history is stored in Postgres per runner per session, as an ISO-8601 `TEXT` column rather than native `timestamptz` (a deliberate scope-limiting choice made when `SessionStore` was ported off SQLite, which had no native datetime type — safe today because every write normalizes to UTC first, but a tracked follow-up, not a neutral default). The `GET /locations/{sessionCode}` endpoint returns only each runner's latest live position.
- **This build has no SQLite fallback** — `SessionStore` requires `ConnectionString` to point at a reachable Postgres instance to start at all. Staging and Production were cut over to one shared Postgres instance on 2026-07-22 (see [`.ai/plans/shared-database-cutover.md`](../.ai/plans/shared-database-cutover.md) for the full rollout history) — both environments' `dot-watcher-server-secrets` now include `ConnectionString`, wired into each Deployment's pod spec as an explicit `secretKeyRef` env var (this had to be added manually via `kubectl patch`; `server/.deploy.yaml` doesn't express it yet — see the plan doc's follow-up note before doing a from-scratch redeploy).
- `CreateSessionForUser`'s duplicate-name check and insert aren't wrapped in one transaction and `session_name` has no unique constraint, so two truly-concurrent requests for the same name can both pass the check (a known, pre-existing TOCTOU gap, more reachable now that Postgres allows real concurrent writes than it was under SQLite's single-writer locking). Not fixed here; candidate fix is a partial unique index on `session_name WHERE archived_at IS NULL` plus handling the resulting unique-violation error.
- CORS is open (`AllowAnyOrigin`) — appropriate for a private home lab deployment.
- Session codes identify sessions but no longer grant access by themselves. Authenticated users must be stored as session members before they can read live locations or recordings.
- User access tokens are short-lived, include a token ID, and are revoked server-side by `POST /auth/logout` until expiry plus configured clock skew. Token validation also checks that the account row still exists, so `DELETE /me` invalidates other outstanding tokens for the deleted user.
- The web client keeps app-user access tokens in `sessionStorage` and clears older `localStorage` token keys on sign-in/sign-out.
- Repeated failed login attempts are temporarily locked out per username/IP. This is process-local throttling and should be backed by edge or identity-provider rate limits before public launch.
- Session listing and debug logs require bearer auth so public callers cannot enumerate all recorded sessions or recent GPS log lines.
- `runnerName` is accepted for backwards-compatible payload shape, but the server stores the authenticated member display name instead of trusting this client-supplied value.
- The local HMAC token implementation remains a prototype identity layer. For public or semi-public deployment, prefer ASP.NET Core authentication/JWT bearer middleware or an OIDC provider with refresh tokens, key rotation, account recovery, and centralized audit/rate-limit controls.
