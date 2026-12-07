# Server notifications: Plan

*DotWatcher, 8 December 2026. Status: nothing built. Builds on [`server-alerts.md`](server-alerts.md) (25 November),
which covers phones that are tracking. This plan adds real push, so the server can reach a phone at any time.*

**Goal:** the server decides when a phone shows a notification, what it says, and what a tap opens. The phones only
show it.

Today both apps decide for themselves. They compare one Go reply with the last, and say "DW: MR has joined" when
someone new appears ([`crew-out-alerts.md`](crew-out-alerts.md)). That only works while you're tracking. Each new
kind of alert also means writing the same logic twice, once per app.

The bug that started `server-alerts.md` is fixed on both phones: group members are skipped (`inGroup`). The reason
for moving the decision to the server still stands.

CI checks the builds and tests. Tick boxes as work lands: `- [ ]` → `- [x]`.

## The flow

```text
 1. Something happens            a crew member starts a Go run
            │
 2. Server decides who hears     crew who are out now, not blocked, visible,
            │                    with that alert switched on
            ▼
 3. Server writes a notification one row per person, in the outbox:
            │                    id, kind, title, body, tap, expires
            ▼
 4. Server picks how to send it
       ┌────┴───────────────────────────┐
       │ phone tracking right now       │ phone not tracking
       ▼                                ▼
 5a. Flag in its next reply       5b. Push: APNs (iPhone)
     "alerts": 1                       or Firebase (Android)
       │                                │
 6a. Phone fetches:                     │
     POST /me/alerts/take               │
       │                                │
       └──────────────┬─────────────────┘
                      ▼
 7. Phone shows it: the server's title and body, the alert id as its identifier
                      │
 8. Tap opens what the server named (the Go map, a group, the crew sheet)
                      │
 9. Phone says it was shown and tapped (for the Activity tab, and so it isn't sent again)
```

### 1. Something happens
Each kind of notification has one **producer** on the server, at the place the event already happens. For example,
the first position of a new Go run in `AddCasualPosition`.

### 2. The server decides who hears
The producer works out the recipients, using the rules the server already has:
- **Who:** crew only for `crew_joined`; the members of a group for group alerts.
- **Blocking and visibility:** blocked people never; nobody whose crew visibility is off.
- **Settings:** each person's own switch for that kind (see "Settings move to the server").
- **Rate limits:** at most one of the same kind about the same person within 30 minutes. This replaces the phones'
  cooldown.

### 3. The server writes a notification
One row per recipient, in a new `notifications` table:

| Column | Example |
|---|---|
| `id` | a GUID |
| `user_id` | who it's for |
| `kind` | `crew_joined` |
| `title`, `body` | "DW: MR has joined", "Started a Go run" |
| `tap` | `go_map` (what a tap opens; see below) |
| `subject_id` | MR's user id (for rate limits and "already sent") |
| `created_at`, `expires_at` | expires 10 minutes later for `crew_joined` |
| `sent_by`, `sent_at` | `reply` or `push`, and when |
| `shown_at`, `tapped_at` | from the phone |

This is a table, not memory as `server-alerts.md` planned. Push needs retries, and a deploy shouldn't lose a waiting
notification. Rows are deleted after 7 days by the existing hourly cleanup.

### 4. The server picks how to send it
- **Tracking:** if the phone sent a Go position in the last 2 minutes, use its next reply (5a). It's free and fast,
  and works on satellite without a push service.
- **Not tracking:** send a push (5b).
- **Fallback:** if a reply flag isn't fetched within 60 seconds, send it as a push instead. That covers a phone that
  stopped tracking just after the server chose the reply.

### 5a. Reply flag, then fetch
As in `server-alerts.md`: `"alerts": 1` at the top of the Go `POST /location` reply, left out when nothing is
waiting. The phone calls `POST /me/alerts/take`, which returns the waiting notifications and marks them sent.

### 5b. Push
- **iPhone:** APNs, with a token-based key (a `.p8` from developer.apple.com) kept as a server secret.
- **Android:** Firebase Cloud Messaging (HTTP v1), with a service account kept as a server secret.
- **Push type:** a visible notification with the title and body, so it shows even when the app isn't running. The
  alert `id` and `tap` go in the push's data. On iPhone, the `id` is also the collapse id, so a retry replaces the
  first one rather than showing twice.
- **Devices:** each phone registers its push token with `PUT /me/devices`. A token APNs or Firebase says is no longer
  valid is deleted. Signing out removes the phone's token. Deleting an account removes them all.

### 6–8. The phone shows it
- **Text:** the phone shows the server's title and body. A new kind needs no app update, unless its tap needs a new
  screen.
- **No repeats:** the alert `id` is the notification's identifier on both phones, so one alert can't show twice even
  if it arrives by both routes.
- **Tap:** `tap` says what to open: `go_map`, `group:<sessionId>`, `crew`, or nothing (just open the app). A `tap`
  the phone doesn't know opens the app.

### 9. The phone reports back
`POST /me/alerts/{id}/seen` with `shown` or `tapped`. The server records it, and the Activity tab can show it. It
also lets the server skip the push fallback if a phone shows an alert but the take reply was lost.

## Settings move to the server
The phones' switches (Crew alerts today) become account settings: `GET/PUT /me/notification-settings`. The server
checks them in step 2, so it never sends what would be thrown away, and the setting follows you to a new phone.

- **Default:** on for `crew_joined`, as today.
- **Moving the setting:** the first time a new app version signs in, it sends the phone's current switch to the
  server, then uses the server's value from then on.

## First kinds

| Kind | Who hears | When | Tap |
|---|---|---|---|
| `crew_joined` | Crew who are out | A crew member starts a Go run | Go map |
| `crew_out` (new) | Crew who aren't out | A crew member starts a Go run | Go map |
| `group_ending` | Members of a group | 10 minutes before it ends | The group |

`crew_out` is the first one push makes possible: "MR is out" while you're at home. It needs its own switch, off by
default, because it reaches people who aren't running.

Later kinds this allows: someone joined your group, the organiser moved the meeting point, a message pin near you,
someone accepted you in Find new crew.

## Build steps

### Step 1: outbox and reply flag (server, then both phones)
This is `server-alerts.md` steps 1–3, using the table instead of memory.
- [ ] `notifications` table and cleanup; `crew_joined` producer; tests (crew alert, group member no alert, signal
      drop-out no repeat, blocked no alert).
- [ ] `alerts` count on the Go reply; `POST /me/alerts/take`; `POST /me/alerts/{id}/seen`.
- [ ] iOS and Android: fetch, show with the alert id, open the `tap`. Turn off the phones' own comparison
      (`CrewOutTracker`) when the server sends alerts.

### Step 2: settings on the server
- [ ] `GET/PUT /me/notification-settings`, checked by producers.
- [ ] Phones read and write it, sending their current switch once.

### Step 3: push
- [ ] Apple push key and Firebase project; secrets on the server (`Push:Apns:*`, `Push:Fcm:*`).
- [ ] `devices` table; `PUT /me/devices`; remove on sign-out, invalid token and account deletion.
- [ ] A push sender with retries, and the 60-second fallback.
- [ ] iOS: Push Notifications capability (`aps-environment` entitlement), register at sign-in, handle a tap.
- [ ] Android: Firebase Messaging, `google-services.json`, register at sign-in, handle a tap.
- [ ] `crew_out`, with its switch off by default.

### Step 4: test on two phones
- [ ] Crew starts a Go run while you're out: one alert, by reply.
- [ ] While you're at home, with `crew_out` on: one alert, by push, app closed.
- [ ] Switch off in Settings: no alert either way.
- [ ] Sign out: no more pushes to that phone.

## Compatibility
- **Old phones** ignore the new reply field and keep their own crew alerts. They never register for push.
- **New phones on an old server** see no `alerts` field and keep their own alerts.
- **Removing the phones' comparison:** once every phone in use is on the new version, delete `CrewOutTracker` and its
  Android twin.

## Privacy and the App Store
- **Lock screen:** notifications show crew names on the lock screen. Say so in the privacy policy.
- **Push tokens:** these are a new kind of data held by the server. Check Apple's privacy label definitions before
  submitting.
- **Ask first:** both phones already ask for notification permission (satellite and crew alerts). Push doesn't need a
  new prompt, but `crew_out` should explain itself when switched on.

## Open questions

| # | Question | Suggestion |
|---|---|---|
| 1 | Build step 1 first, or go straight to push? | Step 1 first: it fixes today's alerts without new services |
| 2 | Is `crew_out` (alerts while not running) wanted? | Yes, off by default |
| 3 | Quiet hours, so pushes don't arrive at night? | Not yet; add if anyone asks |
| 4 | On satellite, put the alert in the reply instead of a flag and a fetch? | Yes, to save a request |
| 5 | Where do the Apple and Firebase secrets live? | With the other server secrets in Kraken |
| 6 | Should the web watcher page ever get notifications? | No |
