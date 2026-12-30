# Trip links: one watch link for a whole trip

Status: decisions agreed 30 December 2026. Server and web built on branch `trip-links` (PR #678); iPhone
built on `trip-links-ios`, on top of it. Android not started.

## The ask

A friend on a cycling trip shares a new watch link every day. He'd like one link that lasts the whole trip.

Today a watch link belongs to **one run**. It ends when he stops, so each day needs a new one. It can also end
mid-ride: if the server hears nothing for 30 minutes (`CasualHardStaleCap`), the next contact starts a new run, and the
old link stays on the old run. Long gaps in coverage are normal on a cycling trip.

## Proposal

"Share your run" gets a choice of how long the link works: **This run** (as now, and still the default), **3 days**,
**1 week** or **2 weeks**.

A **trip link** belongs to the person until it expires, not to a run. It shows whichever run they have open:

| When | What the watcher sees |
|---|---|
| Out on Go | The live map, as now |
| Out, but not updating | The last position and "last seen 12 min ago", as now |
| Stopped | "Not out right now", with no position |
| Run closed by silence, not by Stop | "Not out right now · last heard from at 2:14 pm", with no position |
| Expired or turned off | "This link isn't working" |

Watchers still need no app and no account, and the address is still `/watch/{token}`.

### Why not the alternatives

- **Crew:** the watcher needs the app and an account, and it goes both ways. Good for riding mates, a lot to ask of
  a parent.
- **A group of one:** works today as a stopgap. Make a group with "Ends after" set to 5 or 10 days and send its
  "Just want to watch?" link (`/code/{code}`). But the time starts when the group is made, 10 days is the maximum, and
  the code in that link can also be used to join.
- **Watchers** (`watcher-links.md`): permanent and tied to an account. A bigger feature for a different need. Trip
  links don't block it, and may show whether it's needed.

## Decisions (30 December 2026)

1. **Always an end date, 14 days at most.** The link needs no sign-in, so anyone it's forwarded to can use it. The end
   date limits that. No "forever" choice and no extending: make a new link instead.
2. **No position between runs.** Pressing Stop removes it at once, so the link doesn't show where someone is
   sleeping.
3. **It shows every Go run until it expires**, including one that has nothing to do with the trip. The share sheet must
   say so: "Anyone with this link sees you whenever you're out on Go, until Sat 3 Jan."
4. **"Turn off links" ends them all**, run links and trip links. This also covers phones on an older version, whose
   button calls the same endpoint.
5. **Turning links off must work when not out.** Active trip links are listed in "Who can see me" with their end date,
   so nobody forgets one is on.
6. **The server still stores only a hash.** The phone that made the link keeps the address so it can be shared again
   the next day. Another phone on the same account can see that a trip link is on, and turn it off, but can't
   show its address.
7. **No feature flag.** It extends something everyone already has, and nobody gets one without choosing it.
8. **The lengths are 3 days, 1 week and 2 weeks.** A longer tour needs a new link every two weeks.
9. **Watchers see when a silent run was last heard from** ("last heard from at 2:14 pm"). Without it, a rider in a dead
   zone looks the same as one who stopped safely.
10. **A run that goes silent keeps showing its last position**, as now, until the hourly clean-up closes it (up to
    about 90 minutes). That's useful if someone is in trouble; the cost is that a phone that dies at the campsite
    shows the campsite for that long.
11. **The share button stays on the Go map only** in the first version, so a trip link is made once out. The server
    allows making one earlier, for a later version.

## Server

**Table.** A new `casual_trip_links`, separate from `casual_watch_links`, whose `run_id` is required and cascades with
the run (runs are deleted after 7 days, which would take a trip link with them):

```sql
CREATE TABLE IF NOT EXISTS casual_trip_links (
    token_hash TEXT PRIMARY KEY,
    id         TEXT NOT NULL UNIQUE,
    user_id    TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    created_at TEXT NOT NULL,
    expires_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_casual_trip_links_user ON casual_trip_links(user_id);
```

**Endpoints**
- `POST /casual/watch-link`: optional `?days=3`, `7` or `14`. Without it, it does what it does now. Any other
  number is a 400. (In the address, not a body, so phones that send no body are unaffected.) The response gains `id` and `expiresAt` (null for a run link). A trip link doesn't need an open run,
  so it isn't refused with a 409.
- `GET /casual/watch-links`: the caller's unexpired trip links (`id`, `createdAt`, `expiresAt`), never the secret.
- `DELETE /casual/watch-link`: also deletes all the caller's trip links.
- `GET /watch/{token}` and `/watch/{token}/route`: look in both tables. For a trip link, find the owner's open run and
  carry on as now. An expired link is a 404, the same as an unknown one.

**The view.** `CasualWatchView` gains an optional `trip: { expiresAt, runStartedAt, lastHeardAt }`. `runStartedAt` is null when not
out, and tells the page when a new run began, so it fetches that run's route. Between runs, `ended` stays
false and `position` is null, so a tab still open on the old page shows "Waiting for the first position…" and
keeps polling, rather than saying the run has ended. `lastHeardAt` is set only when the latest run closed without
`stopped_by_user`, and only if it closed after the link was made.

**Other places**
- At most 5 unexpired trip links per account; a 409 past that. It stops a pile of forgotten links.
- `CasualMaintenanceService` deletes expired trip links.
- `WatchController` passes the run id to `WatchViewingTracker`. Between runs there isn't one, so skip the activity event.
- The request logs already hide `/watch/{token}` and leave out `/casual/watch-link` responses. Nothing to add, as the
  new list has no secrets in it.

## Web (`WatchPage.tsx`, `watchView.ts`)

- New state `notOut`, with a card in place of the map: "Mia isn't out right now", when they were last heard from (if
  sent), and "This link works until Sat 3 Jan. Leave it open or come back later."
- **Remove the dot, route and pins when a run stops.** The marker effect currently returns early when there's no
  position, which would leave the last one on screen: exactly what decision 2 rules out.
- When the next run starts, show the map, centre on the new position and follow it again.
- Keep polling every 10 s while the tab is visible, slowing to 60 s between runs.
- "This link isn't working" also says the link may have run out.

## iPhone and Android

- **Share sheet** (`ShareRunSheet` on both): the length choice at the top. Today opening the sheet makes a link
  straight away. Keep that for "This run", but make a trip link only when a **Make link** button is pressed, so
  trying out the choices leaves nothing behind.
- Replace "Works until you stop" with the end date and the "whenever you're out on Go" sentence for a trip link.
- **Remember the trip link** across Stop, Go and a restart, in secure storage (Keychain on iPhone, private app storage
  on Android), and clear it at sign-out, expiry or turn-off. Today `CasualStore` clears `watchLink` on every start and
  stop; that stays for run links only.
- With a trip link on, the sheet opens on it, ready to share again.
- **"Who can see me"**: a row such as "Trip link · until Sat 3 Jan" with **Turn off**.
- **Report a failed turn-off.** The iPhone currently ignores errors (`try?`) and clears the link anyway. With a link
  that lasts two weeks, someone with no signal would think it was off while it still worked.

## Words to update

- `LegalPage.tsx`: the privacy policy needs to cover links that last beyond one run.
- `LandingPage.tsx` and the in-app help, where they describe watch links.
- `docs/api-reference.html` and `docs/database-schema.html` don't cover Go or watch links at all, so there is nothing to
  update there.

## Tests

Server (`CasualWatchTests.cs`):
- A trip link follows a second run after the first is stopped.
- It carries on after a gap longer than 30 minutes starts a new run.
- Between runs it gives no position and no route; `lastHeardAt` appears only for a run closed by silence.
- It still works after its first run has been purged.
- It's a 404 once expired, and after "Turn off links", whether or not the person is out.
- Bad lengths and a sixth link are refused, only the hash is stored, and deleting the account removes it.
- With no `days`, a run link behaves exactly as before.

Web (`watchView.test.ts`): the new state and its wording. Phones: reading the new response, and the link surviving a
restart but not a sign-out. Builds and tests run in CI.

By hand: watch a trip link in a browser through Go, Stop and Go again, and check that the dot disappears at Stop.

## Order of work

1. Server and web together. Nothing changes for anyone until a phone asks for a trip link.
2. iPhone, then Android.

The current trip will probably be over by then, so use the group workaround for it.

## Checklist

- [x] Answer the open questions
- [x] Server: table, endpoints, view, clean-up, tests
- [x] Web: "not out" state, clearing the map, wording, tests
- [x] iPhone: length choice, remembered link, "Who can see me" row, failed turn-off
- [ ] Android: the same
- [x] Privacy policy
- [x] In-app help on iPhone
- [ ] Landing page, and in-app help on Android
- [ ] By hand on an iPhone, once the server is out: make a trip link, stop, restart the app, Go, and share it again; turn it
      off with no signal and see the error
- [ ] By hand: Go, Stop, Go again with the page open; the dot disappears at Stop
