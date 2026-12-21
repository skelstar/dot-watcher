# Password reset: Plan

*DotWatcher, 21 December 2026. Status: decided; steps 1 to 3 written, see "Where things stand" at the end.*

**Goal:** someone who forgets their password can set a new one from an email link, without asking Sean.

- **Web first.** The iPhone and Android apps come after, in their own step.
- **Why now:** every reset today is done by hand in the database (callumlltt, 21 December).

## Decisions

| Question | Decision |
|---|---|
| Accounts with no email (older ones, like "callumlltt") | Ask for one at their next sign-in |
| Is the email checked? | Yes, with a link, before it can be used for a reset |
| Does "Forgot password" say if the account exists? | No. Always the same reply |
| How long does a reset link work? | 1 hour, once. A newer link cancels older ones |
| After the new password is set | Signed in straight away, back on the page they started from |
| Other phones and browsers signed in as them | Signed out |
| Password rule | 8 or more characters, as everywhere else |
| Confirm field | Kept, with a "Show" toggle on both fields |
| Password manager tip | None. The fields are marked so managers offer to make and save one |
| Email provider | Amazon SES, on a personal AWS account (costs cents a year) |

## The flow

### Forgot password
1. The sign-in panel (`SignInPanel.tsx`) gets a **"Forgot your password?"** link under the password field.
2. It switches the panel to: "Enter the email you use for DotWatcher." One email field and **Send link**.
3. After sending, always: **"If that email has an account, we've sent a link to it. It works for an hour."**
   The same text whether or not there's an account, so nobody can test which emails are signed up.
4. The email: subject "Reset your DotWatcher password", one button, "Didn't ask for this? Ignore this email. Your
   password hasn't changed."

### New password
5. The link opens `/reset-password#<token>`. The token is after the `#` so it never reaches the server's request log
   or another site's referrer.
6. The page: **"Choose a new password"**, two fields ("New password", "Type it again"), a Show toggle, and **Save
   password**. The button says what's missing above it: "8 or more characters" or "The two passwords don't match".
   Fields use `autocomplete="new-password"`, with the email in a hidden `username` field, so password managers save
   it against the right account.
7. If the link is used, too old or replaced: "This link has expired. Send a new one" (back to step 2).
8. On save: signed in, a short "Password changed" note, then the page they were on when they tapped "Forgot your
   password?". With none (or if the link is opened on another device), the start page.
9. A second email: "Your DotWatcher password was changed. If this wasn't you, reply to this email."

### Adding an email at next sign-in
10. The sign-in reply says when the account has no confirmed email. Sign-in still works; nothing is blocked.
11. The web then shows: **"Add your email"**, "So you can reset your password if you forget it." Email field,
    **Send confirmation** and **Not now**. "Not now" asks again at the next sign-in, never more than once a day.
12. The confirmation email's link opens `/confirm-email#<token>`: "Email confirmed." Until then it can't be used
    for a reset, so a typo can't lock anyone out.
13. Accounts whose username is already an email (everyone who signed up since email was required) get that email
    copied in as the address on file, **not confirmed**: a typo like `bob@gmial.com` would send Bob's reset link to a
    stranger. They are asked once, with the address filled in: "Confirm your email", one tap sends the link. The same
    goes for new sign-ups and for guests who make an account (decided 21 December).

## Server

### Data
- `users.email` (text, may be empty), unique ignoring case. Filled from `username` where the username is an email.
- `users.email_confirmed_at`.
- `users.tokens_valid_after`: a token issued before this time is refused. Set on a password reset.
- New table `account_links`: `token_hash` (SHA-256 of the token; the token itself is never stored), `user_id`,
  `purpose` (`reset` or `confirm_email`), `email`, `return_to`, `created_at`, `expires_at`, `used_at`.
  Rows are deleted a day after they expire.

`return_to` is kept here, not in the link, so the link can't be made to send anyone to another site. Only paths on
our own site are accepted (starting with one `/`).

### Endpoints
All under `/auth/` or `/me/`, so request bodies stay out of the request log (`Program.cs`).

- `POST /auth/password-reset` `{ email, returnTo }`: always `202` with no body. Sends the email only when the email
  is confirmed on a full account (never a guest or bot).
- `POST /auth/password-reset/complete` `{ token, password }`: checks the link, sets the hash, sets
  `tokens_valid_after`, marks the link used, clears the failed-sign-in lockout for that account, sends the "changed"
  email. Returns the same reply as sign-in plus `returnTo`.
- `POST /me/email` `{ email }`: saves it unconfirmed and sends the confirmation. `409` if another account has it.
- `POST /auth/confirm-email` `{ token }`: confirms it.
- Sign-in, `/me` and register replies gain `needsEmail` (true when there's no confirmed email). Older phones ignore it.
- Sign-in accepts the email as well as the username.

### Limits
- Reset emails: 3 an hour per email address, and 100 an hour across the server (not per IP: behind the front proxy
  every caller can look like one address, as `GuestJoinLimiter` notes). Only a real send counts, so asking about
  addresses with no account can't use up anyone's allowance. Over a limit still replies `202` and sends nothing.
- Confirmation emails: 3 an hour per account.
- Kept in memory, like `AuthAttemptLimiter`.

### Signing out other devices
`UserTokenAuth.TryAuthenticate` already reads the account row on each request (`GetGuestAndBot`). Read
`tokens_valid_after` in the same query and refuse a token whose `iat` is earlier. The new token from the reset is
issued after it, so it works.

### Sending email
There's no email code yet, so this comes first.
- **Amazon SES** (decided 21 December). About $0.10–$0.16 per 1,000 emails with no monthly fee, so a few cents a year
  at our size, and no hard monthly cap. Postmark's free plan (100 a month, then sending stops) and Cloudflare Email
  Service (beta; needs Workers Paid to email users) were the other options.
- A **personal** AWS account, not a work one.
- Sender `no-reply@skelstar.io` (or a `mail.` subdomain), with SPF, DKIM and DMARC records, or the emails go to spam.
- An IAM user that can only send (`ses:SendEmail`), whose access key goes into the `dot-watcher-server-secrets`
  secret, like `JwtSigningKey`. With no key set (local dev, tests) the email is written to the log instead of sent.
- Use the SES v2 API through the AWS SDK for .NET (`AWSSDK.SimpleEmailV2`), not SMTP.
- Plain, short emails: text plus a simple HTML version, no images.

## Build steps

### 1. Email sending (server)
- [x] Sean: in a personal AWS account, verify skelstar.io in SES (one region, e.g. `ap-southeast-2`) and add its DKIM,
      SPF and DMARC records to the DNS. Done 21 December in Sydney, through SES's Cloudflare button: DKIM CNAMEs,
      `mail.skelstar.io` as the MAIL FROM domain (its own MX and SPF, so the root SPF for Cloudflare Email Routing is
      untouched) and `_dmarc` at `p=none`.
- [ ] Sean: apply for production access (requested 21 December, waiting). New SES accounts are in a "sandbox" that only sends to verified addresses.
      The form asks what the emails are: "Account email confirmations and password resets, only to people who signed
      up, a few dozen a month." Approval can take a day or more, so do this first.
- [x] Sean: make the send-only IAM user (`dotwatcher-ses-sender`).
- [ ] Sean: add its key and region to the secret, wired into the Deployment (see server/README.md, "Runtime secrets").
- [x] An `IEmailSender` with an SES version and a log-only version (`server/Email/Email.cs`).
- [x] Log every failed send clearly, and show emails sent this month on the admin page (the Email tab).
- [x] An admin-only "send a test email" endpoint, to check delivery before anything depends on it.

### 2. Accounts get emails (server)
Written on branch `password-reset-accounts` (21 December), not yet compiled:
- [x] The new columns and the copy from email usernames, unconfirmed (on every start, only for accounts with no email).
- [x] `account_links`, `POST /me/email`, `POST /auth/confirm-email`, `needsEmail` and `email` in the replies.
- [x] Sign-in by email (a username always wins over another account's email).
- [x] Tests (`AccountEmailTests.cs`): copy-in, duplicate email, confirm link used twice, expired link, replaced link, limits.

Changes from the plan while building it:
- Only a **confirmed** address is unique, so someone typing another person's address can't block them from using it.
  `POST /me/email` is refused only when another account has it confirmed (`409`).
- An account with a confirmed email can't swap it for another yet (`409`); that comes with "change email" on the account screen.
- An email username is **not** counted as confirmed, at start-up, at register or when a guest makes an account: it is
  filed as the address on file, and `needsEmail` stays true until its owner opens the link. Registering a username that
  is another account's confirmed address is refused.
- `POST /me/email` and its replies are left out of the request log, as `/auth` already is.

### 3. Reset (server)
Written on branch `password-reset-link` (21 December), stacked on `password-reset-accounts`; the whole server suite
passes locally (657 tests):
- [x] The two reset endpoints, limits, `tokens_valid_after`, lockout cleared, "changed" email.
- [x] Tests (`PasswordResetTests.cs`): unknown email gives the same reply, unconfirmed address / no email / guest get
      nothing, link used twice, expired, newer link cancels older, a confirmation link can't reset, old tokens refused
      after reset, `returnTo` to another site dropped, password under 8 refused without using up the link, lockout
      cleared, limits, admin list.
- [x] Admin Users tab shows whether each account has a confirmed email (a ✓ column; never the address).

Changes from the plan while building it:
- The reset email is sent **after the reply** (`Response.OnCompleted`), so how long the request takes doesn't say
  whether the address has an account. A failed send is only in the log and the Email tab's counts, never the reply.
- Limits count only real sends, and the server-wide cap (100 an hour) replaces the per-IP one. See Limits above.
- Tokens are refused when `iat` is earlier than the reset's second, so a token made in the very same second as the
  reset still works. Acceptable; the tests wait a second between the two.

### 4. Web
Written on branch `password-reset-web` (21 December), stacked on `password-reset-link`. The client's tests pass (182)
and it builds; not yet looked at in a browser:
- [x] "Forgot your password?" in `SignInPanel.tsx` (`ForgotPasswordForm.tsx`), with the "If that email..." reply.
- [x] `/reset-password` (`ResetPasswordPage.tsx`) and `/confirm-email` (`ConfirmEmailPage.tsx`) in `App.tsx`'s
      `parseUrl`. The token is read once and taken out of the address bar.
- [x] The "Add your email" / "Confirm your email" step after sign-in (`AddEmailForm.tsx`), at most once a day, and
      a button for it in the signed-in view for anyone who tapped "Not now".
- [x] The page they were on goes to the server with the request (`currentPagePath`) and comes back in the reply.
- [x] `auth.ts`: `requestPasswordReset`, `completePasswordReset`, `confirmEmail`, `addEmail`, `refreshAccount`; the
      signed-in account now carries `needsEmail` and `email`.

Changes from the plan while building it:
- The new-password page first asks the server about the link (`POST /auth/password-reset/check`, which uses nothing
  up). A used or expired link says so at once, instead of after a password has been typed, and the reply carries the
  address, which the page shows ("For alice@example.com") and puts in a hidden `username` field so a password manager
  saves the new password against the right account. (First built without this; found while trying it by hand.)
- The page to return to isn't remembered in the browser: it goes to the server with the request, which keeps it with
  the link, so it works when the link is opened on another device.
- The form styles moved out of `SignInPanel.tsx` into `accountFormStyles.ts` so the new forms look the same.
- A "Copy" button beside the new password (on the reset page and on Create account), so a long password a password
  manager made can be kept elsewhere too (`CopyPasswordButton.tsx`, `clipboard.ts`). Not on the phones yet.
- After a link is used in one tab, `refreshAccount` (GET /me) lets other tabs of the same browser stop asking.

Deploy the server before the web. Older phones keep working throughout: nothing they send changes.

### 5. Phones
Written on branch `password-reset-phones` (21 December), stacked on `password-reset-web`. Nothing is compiled or run
here (no Xcode, no Android SDK on this machine): CI builds Android on a pull request, and iOS is built by hand with
`gh workflow run ios-preview.yml --ref password-reset-phones -f screenshots=false`.
- [x] "Forgot your password?" on the iPhone (`AccountEmail.swift`, pushed from the Sign in form in `AuthSheet.swift`)
      and on Android (`ForgotPasswordDialog.kt`, under the password on the sign-in screen), using the same endpoint.
- [x] The "Add your email" / "Confirm your email" step (`AddEmailSheet` on iOS, `AddEmailDialog.kt` on Android): asked
      at most once a day when the app comes to the front (iOS also right after signing in), and always available from
      the Account sheet, which also shows the confirmed address.
- [x] The account now carries `needsEmail` and `email` (saved on the phone, and refreshed from `GET /me` each time
      the app comes to the front, so a link opened in the browser stops the asking).
- [x] Android unit tests: the once-a-day rule and the wire format. iOS has no test target yet.
- [ ] **Open reset links in the app** (universal links on iOS, app links on Android for `/reset-password` and
      `/confirm-email`). Not done: it needs the `apple-app-site-association` and `assetlinks.json` files on the web
      host and the app builds that claim the paths (see `ios-universal-invite-links.md`). Until then the link opens
      the web page in the browser, the new password is chosen there, and the phone signs in with it. That works, with
      one extra step.

Changes from the plan while building it:
- The phones send no `returnTo`: the web page goes to its start page afterwards, which is what a phone user wants.
- "At next sign-in" can't mean much on a phone, because people stay signed in for a year. So it's asked when the app
  next comes to the front (and after a sign-in), at most once a day.

## Open questions
1. ~~Which email provider?~~ Amazon SES (21 December).
2. Sender address and name: "DotWatcher <no-reply@skelstar.io>"? And where do replies to the "changed" email go?
3. Should the Settings / Account screen also let people change their email or password while signed in? Not needed
   for this plan, but it reuses most of it.

## Where things stand (21 December 2026)

For picking this up on another machine. Everything is in git; nothing here is only in a chat.

| Step | Branch | Pull request | State |
|---|---|---|---|
| Plan, and 1: email sending | `password-reset-email-sender` | #612 | Merged to `staging`. Not in `main`, so not in Production |
| 2: email on accounts | `password-reset-accounts` | #613 | Open, CI green |
| 3: the reset itself | `password-reset-link` | none yet | Pushed after step 2; suite passes locally |
| 4: the web pages | `password-reset-web` | none yet | Pushed after step 3; client tests pass and it builds |
| 5: the phones | `password-reset-phones` | none yet | Pushed after step 4; not compiled anywhere yet, CI will |
| SES settings for the server | `dot-watcher-ses-email` in **Tatooine-Configuration** | none yet (open it in the browser: `gh` here can't see that repo) | Pushed, not merged |

Done on the AWS side: SES in Sydney verified for skelstar.io (DKIM, `mail.skelstar.io` MAIL FROM, DMARC `p=none` in
Cloudflare DNS), production access granted, IAM user `dotwatcher-ses-sender` (send-only) with its key in a password
manager.

**Still to do, in this order:**
1. **At home, on Tatooine** (SSH times out from work): put the key in the server's secret. Never recreate the secret
   from `server/.env`, which would drop `ConnectionString`:
   ```bash
   read -rsp "AWS access key id: " AKID; echo
   read -rsp "AWS secret access key: " SAK; echo
   kubectl patch secret dot-watcher-server-secrets -n dot-watcher-server --type merge \
     -p "{\"stringData\":{\"AWS_ACCESS_KEY_ID\":\"$AKID\",\"AWS_SECRET_ACCESS_KEY\":\"$SAK\"}}"
   unset AKID SAK
   kubectl describe secret dot-watcher-server-secrets -n dot-watcher-server   # should list both new keys
   ```
2. Merge the Tatooine-Configuration branch `dot-watcher-ses-email` (adds the three env entries; Flux applies it).
3. Merge #613, then the step 3 PR, then release `staging` to `main` and press deploy in Kraken.
4. On the admin Email tab, check it says "Set up (Amazon SES)", send a test to an address that is **not** verified in
   SES (that proves production access), and look at the Users tab's Email column.
5. Release step 4 with the rest (the web has to go out after the server). "Forgot password" only works for people who
   have confirmed an email, so the first people to do that are the ones asked at next sign-in.
6. Check step 5 compiles (Android: its pull request; iOS: the preview workflow), then try it on a phone. Then open
   the links in the app (universal links and app links), which is the one part of step 5 not built.

Local testing: `docker compose up -d`, then `dotnet run` in `server/` (email goes to the server log without a key; the
link is in it). If a server is already running, `dotnet test --artifacts-path <elsewhere>` avoids the locked exe.
