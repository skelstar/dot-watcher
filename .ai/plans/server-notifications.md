# Server notifications: Plan

*DotWatcher, 8 December 2026. Status: nothing built. Builds on [`server-alerts.md`](server-alerts.md) (25 November).*

**Goal:** the server decides when a phone shows a notification, what it says, and what a tap opens. The phones only
show it.

**No push services.** The server tells a phone about waiting notifications with a count in a reply the phone already
gets. It doesn't use APNs or Firebase (decided 8 December). So the server reaches a phone while it's tracking, and
while the app is open. It can't reach a phone that is doing neither.

Today both apps decide for themselves. They compare one Go reply with the last, and say "DW: MR has joined" when
someone new appears ([`crew-out-alerts.md`](crew-out-alerts.md)). Each new kind of alert means writing the same logic
twice, once per app.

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
 3. Server writes a notification one row per person:
            │                    id, kind, title, body, tap, expires
            ▼
 4. The person's next reply      "alerts": 1 in the Go POST /location reply
    carries a count              (or GET /casual/live or GET /me, while the app is open)
            │
            ▼
 5. Phone fetches them           POST /me/alerts/take
            │
            ▼
 6. Phone shows each one         the server's title and body; the alert id as its identifier
            │
 7. Tap opens what the server named (the Go map, a group, the crew sheet)
            │
 8. Phone says it was shown and tapped (for the Activity tab)
```

### 1. Something happens
Each kind of notification has one **producer** on the server, at the place the event already happens. For example,
the first position of a new Go run in `AddCasualPosition`.

### 2. The server decides who hears
The producer works out the recipients, using the rules the server already has:
- **Who:** crew only, for `crew_joined`. The organiser only, for `group_joined`, and only if they chose it for that
  group. For `group_nearby`, the person who walked into the join zone.
- **Blocking and visibility:** blocked people never; nobody whose crew visibility is off.
- **Settings:** not checked here. The phone drops the kinds you've switched off (see "Settings stay on the phone").
  The exception is `group_joined`, which the organiser turns on per group, on the server.
- **Rate limits:** at most one of the same kind about the same person within 30 minutes. This replaces the phones'
  cooldown.
- **Who can be reached:** a notification is only worth writing for someone whose phone will ask soon. For
  `crew_joined`, that's people out on a Go run right now. An organiser is usually not tracking, so `group_joined`
  waits until their app next asks (see "Group joined").

### 3. The server writes a notification
One row per recipient, in a new `notifications` table:

| Column | Example |
|---|---|
| `id` | a GUID |
| `user_id` | who it's for |
| `kind` | `crew_joined` |
| `title`, `body` | "DW: MR has joined", "Started a Go run" |
| `tap` | `go_map` (what a tap opens; see below) |
| `subject_id` | MR's user id (for rate limits) |
| `created_at`, `expires_at` | 10 minutes later for `crew_joined`; when the group ends for `group_joined` |
| `taken_at` | when the phone fetched it |
| `shown_at`, `tapped_at` | from the phone |

`server-alerts.md` kept these in memory. A table means a deploy doesn't lose waiting notifications, and the Activity
tab can show what was sent and seen. Rows are deleted after 7 days by the existing hourly cleanup.

### 4. The next reply carries a count
`"alerts": 1` (the number waiting) at the top of the reply, left out when nothing is waiting, so a normal reply
doesn't grow.

| Reply | When the phone gets it |
|---|---|
| Go `POST /location` | Every few seconds to minutes while tracking, locked or not |
| `GET /casual/live` | While the Go map is open |
| `GET /me` | When the app opens or comes to the front |

All three carry it. `crew_joined` only needs the Go reply, but `group_joined` needs the other two, because an
organiser is often not tracking.

### 5. The phone fetches them
`POST /me/alerts/take` returns the waiting notifications, oldest first, and marks them taken. An expired notification
is never returned.

### 6–7. The phone shows it
- **Text:** the phone shows the server's title and body. A new kind needs no app update, unless its tap needs a new
  screen.
- **No repeats:** the alert `id` is the notification's identifier on both phones, so fetching it twice can't show it
  twice.
- **Tap:** `tap` says what to open: `go_map`, `group:<sessionId>`, `join:<sessionId>` (a group's join sheet), `crew`, or nothing (just open the app). A `tap`
  the phone doesn't know opens the app.
- **App open:** with the app in front, iPhone and Android show the notification as a banner, as they do today.

### 8. The phone reports back
`POST /me/alerts/{id}/seen` with `shown` or `tapped`. The server records it for the Activity tab.

## Settings stay on the phone
Each phone keeps its own switches (decided 8 December). The server writes every alert, and the phone drops the ones
whose switch is off when it fetches them. It doesn't report those as shown.

| Switch | Kind | Default |
|---|---|---|
| Crew alerts (exists today) | `crew_joined` | On |
| Groups near you (new) | `group_nearby` | On |

- **`group_joined`** has no phone switch. The organiser turns it on per group, and that choice is saved on the server.
- **The cost:** the server writes some alerts that get thrown away. They're small, and few.
- **A new phone** starts with the defaults, as it does today.

## First kinds

| Kind | Who hears | When | Reply that carries it | Tap |
|---|---|---|---|---|
| `crew_joined` | Crew who are out | A crew member starts a Go run | Go `POST /location` | Go map |
| `group_joined` | The organiser, if they chose it for that group | Someone joins the group | Any of the three | The group |
| `group_nearby` | The person, once per group | They walk into a group's join zone while out on Go | Go `POST /location` | The group's join sheet |

Later kinds this allows: the organiser moved the meeting point, a message pin near you, someone accepted you in Find
new crew while the sheet is closed.

## Group joined
The organiser chooses this per group, when they create it.

- **The option:** "Get a notification when someone joins (in app)" on the New group sheet, off by default (see
  [`create-group-sheet.md`](create-group-sheet.md)). The organiser can change it later in the group's sheet.
- **Stored on the group:** a new `alert_on_join` column on `app_sessions`. It isn't an account setting, because each
  group is different.
- **What counts as joining:** joining with the invite code (`JoinSessionByInvite`) or from nearby
  (`JoinNearbySession`). The organiser themselves never counts.
- **Leaving and rejoining:** someone who rejoins within 30 minutes doesn't alert again.
- **The text:** "Aroha joined Hill reps", and a tap opens the group.
- **Several joins:** if the organiser hasn't fetched the last one yet, the server updates it instead of adding
  another: "Aroha and 2 others joined Hill reps". A busy start doesn't fill the lock screen.
- **When the organiser sees it:** at once while tracking, or while the app is open. With the app closed and not
  tracking, the next time they open the app. It's dropped when the group ends.

## Group near you
While you're out on a Go run, walking into a group's join zone tells you it's there, so you can join.

- **The text:** "Hill reps is starting here", and "Tap to join". For a group that asks for a code: "Tap to join with
  the organiser's code". A tap opens that group's join sheet, as tapping it in the nearby list does.
- **Once per group:** the server remembers it has told you about that group, and never tells you again while the
  group is on. Walking out and back in doesn't repeat it.
- **Which groups:** the same ones the nearby list would show you there (`FindNearbySessions`): nearby joining on, not
  ended, you're inside the zone, you're not already in it, and you and the organiser haven't blocked each other.
  The organiser is never told about their own group.
- **Where you are:** your latest Go position, which the server already has. To keep the work small, it checks at
  most once a minute per person, not on every position.
- **Join zone privacy:** the notification only says you're inside the zone, which the nearby list already shows you
  ([`join-zone-privacy.md`](join-zone-privacy.md)). It never sends the zone's centre or size.
- **Setting:** "Groups near you", a switch on the phone, on by default.
- **Expiry:** 10 minutes. You're tracking, so your phone asks within seconds.
- **Not tracking:** no notification. The nearby tile on the start screen already shows groups when the app is open.

**Not possible without push:** "MR is out" while you're at home with the app closed. If that's ever wanted, push
can deliver the same notifications later, without changing the rest of this design.

## Build steps

### Step 1: server
- [ ] `notifications` table and cleanup; `crew_joined` producer. Tests: crew get an alert; a group member doesn't; a
      signal drop-out doesn't repeat it; a blocked person doesn't get one; an expired one isn't returned.
- [ ] `alerts` count on the Go `POST /location`, `GET /casual/live` and `GET /me` replies; `POST /me/alerts/take`;
      `POST /me/alerts/{id}/seen`.
- [ ] `group_joined`: the `alert_on_join` column; `alertOnJoin` when creating a group; changing it later (owner
      only); the producer on both kinds of join. Tests: the organiser hears when it's on, nobody when it's off,
      several joins become one, a quick rejoin doesn't repeat.
- [ ] `group_nearby`: the producer on Go positions, at most once a minute per person, once per person per group.
      Tests: inside the zone, one alert; walking out and back in, none; already a member, none; the organiser, none;
      blocked, none; a coded group says so.
- [ ] API docs.

### Step 2: iOS and Android
- [ ] When the reply has `alerts`, call `take`, and show each one with the alert id and its `tap`.
- [ ] When the server sends alerts, turn off the phones' own comparison (`CrewOutTracker`).

- [ ] "Get a notification when someone joins (in app)" on the create sheet and in the organiser's group sheet.
- [ ] The `join:<sessionId>` tap opens that group's join sheet.

### Step 3: phone switches
- [ ] "Groups near you" switch in Settings on both phones, on by default.
- [ ] Fetched alerts whose switch is off are dropped, and not reported as shown.

### Step 4: test on two phones
- [ ] Crew starts a Go run while you're out: one alert, with the phone locked.
- [ ] A group member who isn't crew: no alert.
- [ ] Crew loses signal and comes back: no second alert.
- [ ] Switch off in Settings: no alert.
- [ ] Create a group with "Get a notification when someone joins (in app)" on, then join it from the other phone: the organiser gets
      one alert. With it off: none.
- [ ] Out on Go, walk into a group's join zone: one alert, and the tap opens its join sheet. Walk out and back in: no
      second alert.

## Compatibility
- **Old phones** ignore the new reply field and keep their own crew alerts.
- **New phones on an old server** see no `alerts` field and keep their own alerts.
- **Removing the phones' comparison:** once every phone in use is on the new version, delete `CrewOutTracker` and its
  Android twin.

## Privacy
- **Lock screen:** notifications show crew names on the lock screen, as they do today.
- **Permission:** both phones already ask for notification permission (satellite and crew alerts). Nothing new is
  needed.

## Decisions (8 December)
- **No push notifications** (APNs or Firebase) for now. Maybe later: the same notifications could be delivered by
  push without changing the rest.
- **Settings stay on the phone.** See "Settings stay on the phone".
- **Satellite: no change.** The phone fetches with the count, like any other connection. Alerts are rare enough that
  the extra request doesn't matter.
- **The count goes on the Go `POST /location`, `GET /casual/live` and `GET /me` replies.**

## Open questions

| # | Question | Suggestion |
|---|---|---|
| 1 | Table or memory for waiting notifications? | Table: survives deploys and feeds the Activity tab |
| 2 | Should "Get a notification when someone joins (in app)" start on instead? | Off: organisers of big events may not want it |
| 3 | Also alert the organiser when someone leaves? | Not yet |
| 4 | Should "Groups near you" start on? | Yes: it's the point of nearby joining |
| 5 | Tell people about groups near them only when they're out on Go, or also when the app is open? | Only on Go: with the app open, the nearby tile already shows them |
