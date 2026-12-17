# Bot-dot army — Plan

*DotWatcher — plan, November 2026, revised 16 December 2026 ("no impact", "server commands, dumb service", then "a bot is a phone analog", then Revision 6, "a bot is a guest phone"). **Revision 6 (next section) supersedes revisions 3 to 5.** The old design was built on branch `bot-dots` (never merged). Server part 1 (#569, `bot-dots-server`) is superseded: close it, do not merge it.*

Goal: a separate service that runs "bot-dots" (robot runners). They send positions like real runners, so people see
them as **grey dots** on the casual map, and a person can add one as **crew** to practise the crew flow. The service
spawns bot-dots near people who are using the app so the map isn't empty. Related:
[`casual-tracking.md`](casual-tracking.md), [`crew-management.md`](crew-management.md),
[`nearby-join.md`](nearby-join.md), [`crew-feature-flag.md`](crew-feature-flag.md).

Tick boxes as work lands: `- [ ]` → `- [x]`. Per `AGENTS.md`, build/test verification is left to CI on the PR.

---

## Revision 6 (18 December 2026): a bot is a guest phone, commanded directly

Sean's decisions, on top of everything above. **Supersedes revisions 3 to 5.** Bots are not for filling the map
automatically. They are for demos and tests, and they go **in real groups**. So the "no impact on anything else" rule
is dropped on purpose, and with it the ambient idea (planner, `wander`, cells, the `bot-dots` audience, the nearby
append, `BotDotStore` as a separate store, bot tokens, the `POST /location` branch).

**The idea:** the bot-service gives each bot the same life a phone has, through the **public API only**. The server
does not know a bot from a guest phone, except for one flag (point 4).

1. **Identity: a guest account.** Scan and Run is merged to staging: `POST /auth/guest` makes a guest account and joins
   a group in one step, with initials or a race number, and returns a token. A bot does exactly that. Needs the
   `guest-join` switch on and a group that allows guests (a race group made in admin). Guests are purged 30 days after
   their group ends (`KeepGuestUntilAfter`), so cleanup mostly exists already. A bot in a group that does **not**
   allow guests needs a real account; that is a later option, not part of the first build.
2. **The instruction** (one HTTP endpoint on the service, bearer `BotService:Token`, in-cluster only):
   `POST /bots` with
   `{ name or initials, raceNumber?, joinCode, route (GPX or point list), startPosition?, paceSecPerKm, spreadPct?, startAt?, endStillSeconds (default 120) }`.
   `name`/`initials` is what the group shows; `paceSecPerKm` is the characteristic (6 min/km = 360); `spreadPct` and a
   seeded jitter make a crowd of bots not move in lock step. `startPosition` is where it appears before `startAt`
   (default: the route's first point).
3. **The bot's life:** join the group with the code, post `POST /location` every 15 s like a phone (cadence, jitter and
   backoff, as the apps), walk the route at its pace, **stand still at the end for about two minutes**, then end its
   tracking and stop. Position is a pure function of `(route, pace, seed, startAt, now)`, so a restarted service puts a
   bot back where it should be. The service keeps an in-memory list of its bots and their tokens; if it restarts it
   forgets them, and the instruction is simply sent again (idempotent by a caller-supplied `botId`).
4. **The `is_bot` flag (decided 18 December: option A, stored briefly).** Bots are ordinary guests as far as the group
   can tell, so they write ordinary rows (`casual_runs`, `location_updates`) and every live view, the watch feed and the
   organiser's list work unchanged. A guest posts to the *casual* session (a Go run, stored in Postgres and read in SQL
   by every live view), not to a named session, so keeping bot positions in memory only would have meant changing all
   those reads (option B, rejected). The flag instead does three things: `POST /auth/guest` accepts it only with the
   service's secret (`X-Bot-Service-Secret`, `Bots:ServiceSecret`; none configured means bots are off); admin user
   counts leave bots out; and bots are **deleted with all their data** by the hourly maintenance once they have no open
   run and 15 minutes of quiet, or 48 hours after they were made. Bots skip the guest-join rate limit and the 30-day
   keep.
5. **Safeguards (small, because it is production with real groups).** The service only joins a group whose code it is
   given in an instruction. A hard cap on bots per instruction and in total. `BotService:Token` and an
   `Admin`-only way to reach the service. Bots show as ordinary people to members, so the organiser should be the one
   who hands over the join code. No other app change: **no phone change at all**.
6. **Source of instructions:** an admin (curl, or a tab in the admin page later). The server is not involved in
   commanding.

### Instruction types (added 18 December 2026)

`POST /bots` takes a `type`. Everything below the line "Common" is the same for every type; only the movement differs.
The service treats a type as a **movement strategy**: given the bot's seed and the time, where is it now?

**Common to all types:** identity (name or initials, race number), the group join code, persona (pace, jitter, `spreadPct`),
`startAt`, `botId` (for idempotence), the lifecycle (join, post every 15 s, finish, stand still, stop), the caps.

| Type | Movement | Reproducible after a restart? | Notes |
|---|---|---|---|
| `route` | follow a path at a pace, stand still at the end (**first build**) | yes, from `(route, pace, seed, startAt, now)` | as described above |
| `wander` | start at a position, head in a bearing, drift a little, at a pace | yes, if the seed fixes the drift | first cut is a plain bearing walk with no routing (it will cross buildings and water); road- or trail-following reuses the old `Wanderer` and Valhalla, a later option |
| `follow` | trail a user at a distance | no, it depends on the target's live position; after a restart it picks up from wherever the target is | see below |

**`follow`:** the bot is a member of the group, so it reads the group's live positions through the normal public API,
like a phone. It needs no server change, but the target must be in the same group and only what the group rules show a
member is visible to it. Open points: the target should be someone who knows (Sean testing, say); the bot keeps a
distance behind rather than sitting on top of them; a maximum follow time; what it does when the target stops being
visible (stand still, then stop).

Build `route` first, but write the service around the type and the strategy from the start so the others slot in
without touching the join, post and lifecycle code.
**What is reused from `origin/bot-dots`:** `BotServerClient` (HTTP, retry, post location; swap register/login for
`/auth/guest`), the movement and `Wanderer`-free route walking, the persona/jitter, the tests. **Not reused:**
`Wanderer`, `Router`, Valhalla, `Spawner`, the cells client.

**Build order:**
- [x] (built, pushed, no PR, not compiled) Server `bot-dots-guest` from staging: `is_bot` column on users, accepted on `POST /auth/guest` only with the
      service secret; in-memory latest position for bot accounts in `AddPosition` and the two live reads; excluded from
      admin counts. Tests: a bot post writes no `location_updates`/activity rows; a normal guest is unchanged; the
      flag cannot be set without the secret; the group sees the bot in the live read and the watch feed.
- [x] (built, pushed, not compiled) Service `bot-dots-service` from `origin/bot-dots`: `POST /bots`, the guest-join client, the route walker at a
      pace, end-still then stop, the cap, tests for the walker (pace, end stand, restart).
- [ ] Try it once in a small test group (a race group with guests allowed) before using it anywhere real.

**Still open:**
- Are bots allowed into groups that do not allow guests (needs a real account, and the `users.botdot-` prefix idea)?
- Do any bots need to appear in a group's finish list or results (they would not, as they store nothing)?
- Does "end session" mean only stop tracking, or does the service also leave the group?
- Where the service runs (Kraken cluster, as the old design) and whether it ever commands Staging (there is only
  Production now: see [`single-environment`]).

---
## Revision 3 (16 December 2026): no impact on anything else

**Rule: until we choose to use bot-dots, they touch no Go run, group, crew, session, account or table, and
switching them off leaves the server doing exactly what staging does today.** The first build (`origin/bot-dots`,
last worked on 11 Nov) made bots ordinary accounts that sign in and track like phones. That puts bot rows in
`users`, `casual_runs` and `location_updates`, changes the live SQL, adds a register rule and a purge job, and so can
reach anything that reads those tables (activity events, admin counts, Nearby join, crew and server alerts, the
What's new tile). That is the opposite of "no impact", so it is replaced.

**The design (supersedes decisions 3, 4 and 7, the "Server additions" list, and P1/P2 below):**

1. **No accounts, no rows.** The service sends all its bot-dots in one batch, `PUT /bots/positions`
   (admin bearer, every 15 s): `[{ id, lat, lon, heading, at }]`. The server keeps only the **latest position of each
   bot, in memory** (`BotDotStore`), and drops a bot after 60 s without an update. Nothing is written to Postgres,
   recordings, activity events or logs of people. A server restart forgets the bots and the next batch (at most 15 s
   later) brings them back.
2. **Two switches, both off by default.**
   - `Bots:Enabled` (config, default `false`). Off: `/bots/*` return 404, the store is never created, and the
     live code paths do not even look. No existing query, model or JSON changes.
   - **Audience**: when enabled, bot-dots are added **only for accounts granted the `bot-dots` feature** (the same
     kind of grant as `tile-edit`; features granted per user, not the "on unless switched off" default). Later we flip
     `Bots:Audience` from `granted` to `everyone` to go wider. So we can try them in production with only Sean
     seeing them.
3. **Where bot-dots show up: the grey "nearby" layer only.** After `CasualVisibility.ForViewer` has built the
   viewer's real nearby list, a small step appends bot-dots within 5 km of the viewer's placed position, if the viewer
   is in the audience and has "show me to people nearby" on (the same reciprocal rule as real strangers). Both
   `GET /casual/live` and the `POST /location` reply go through it. `isBot` is only in the JSON when true, so a
   poll with no bot-dots is byte-for-byte what it is today.
4. **~~Where to put them: `GET /bots/cells`~~ Superseded by Revision 4 (the server plans placement itself).** (admin bearer, 404 when off): coarse geohash-6 cells with a count of
   real people who are live and visible to non-crew. It only *reads* the casual snapshot the server already
   builds (`GetCasualSnapshot`), changes no query, returns no user ids and no exact positions.
5. **What a bot-dot can never do** (because it has no account): join or create a group, be crew, join a session or
   event or race, appear in Nearby join, trigger a crew or server alert, show in "Happening near you", count in
   admin user lists or activity, be watched, be recorded or replayed, be followed by a watcher link, get a push.
6. **Practice crew (P3) is parked.** It needs crew rows and an account per user, which breaks the rule above. It
   gets its own plan and decision later; nothing in this revision builds it.
7. **Games stay Future.** A game bot lives in a session its players joined, with its own consent basis.

**Known limits, accepted for now:** the store is in one server's memory, and Staging and Production are separate
processes on one database, so the service posts to one (Production, to match who it is for). Bot-dots do not exist on
the other server's map. If that matters we add the other server as a second target (it is one config line), not a
shared table.

**Reuse from `origin/bot-dots`:** movement engine (`BotRunner`), personas, `Wanderer`/`Router`/`Spawner`, `Geo`,
`Polyline`, their tests, `GeoHash`, the Dockerfile, `.deploy.yaml`, README and the Valhalla spike. **Drop:** the
account register/login/start/stop client, `users.botdot-` prefix rule, the purge change, `IsBot` on
`CasualLiveEntry`, the admin user-list flag, and the changed live SQL.

**Rebuild order:** (1) this plan, (2) `bot-dots-server` from staging: `BotDotStore`, `PUT /bots/positions`,
the fleet planner and `PUT /fleet` client (Revision 4), the append step, the audience feature, tests that prove "off = identical output" and "no table
is written", (3) `bot-dots-service` from `origin/bot-dots`, with the poster reduced to one batch `PUT`.

---

## Revision 4 (16 December 2026): the server commands, the service moves

Sean's pivot, on top of Revision 3 (which still holds: no accounts, no rows, in-memory positions, two switches).
**The server is the brain; the bot-service is deliberately dumb.** It doesn't know about users, groups, cells or
who sees what. It is told which dots to run, and it sends positions back. Two uses from day one: **ambient** grey dots
for general use, and **demos** such as simulating a 100 km ultra-marathon.

**Decisions (answered 16 Dec):**
1. **The server pushes commands to the service** (not the service polling). The service exposes a tiny HTTP endpoint
   (`BotService:Token` bearer, in-cluster only). The server needs `Bots:ServiceUrl`.
2. **The command is the whole desired fleet, not "spawn one".** `PUT /fleet` with every dot that should be running.
   The service diffs against what it has: starts new ids, retires missing ones, leaves the rest. The server sends it
   on any change **and every 30 s as a heartbeat**, so a restarted service is back in step within 30 s and nothing is
   lost. Movement is a pure function of `(path, persona, seed, startAt, now)`, so a restarted dot rejoins where it
   should be. The service holds no state worth keeping.
3. **The server allocates the id and the name** (`b-17`, "Bot 17", or a made-up runner name for a demo). The service
   echoes the id with every position; the server drops positions for ids it didn't issue.
4. **The service still picks its own routes for ambient dots** (it keeps Valhalla and `Wanderer`). The ambient
   command is `{ id, name, kind: "wander", centre (cell centre), minM, maxM, persona, until }`. It carries a coarse
   cell centre, never a user position. **Demo dots are given a path**: `{ id, name, kind: "follow", path, startAt,
   paceSecPerKm, spreadPct, persona }`, since a 100 km course is a known GPX, not a wander.
5. **Who decides what is shown is the server alone.** Each dot has a `kind` (ambient, demo). The server maps it
   to a display rule: ambient to the grey nearby layer (reciprocal opt-in, 5 km, and the `bot-dots` audience from
   Revision 3), demo to its demo session. The service never sees any of that.
6. **The ambient planner moves into the server.** The server already knows where live people are, so it works out
   "K minus real, capped, by time of day" per cell itself (K, caps and curves are server config) and puts the result
   in the fleet message. `GET /bots/cells` is **dropped**; the service learns no one's whereabouts.
7. **Demos are an in-memory demo session** (like `dw-demo`): runners are bot-dots, nothing stored, no replay,
   no real group or Go run touched. Started by `POST /admin/bots/demos` (admin bearer): `{ name, path, startAt,
   count, finish-time spread, names }`. The server allocates ids and names and adds them to the fleet message; ending
   or restarting the server ends the demo. A stored, replayable demo (real session rows) is **not** in scope; it would
   need its own switch because it breaks the no-impact rule.

**Wire summary**
```
server ──PUT /fleet (desired dots, every change + 30 s)──► bot-service     (server -> service, Bots:ServiceUrl)
server ◄──PUT /bots/positions [{id,lat,lon,heading,at}] every 15 s── bot-service   (service -> server, unknown ids dropped)
admin  ──POST /admin/bots/demos──► server                                   (starts a demo; server then commands it)
```

**What changes in the build:** server gains `BotFleetPlanner` (ambient counts and ids), `BotDemoStore`, the
`PUT /fleet` client with heartbeat, plus Revision 3's store and append step. Service loses the cells client and spawner
(its policy moves to the server) but keeps movement, `Wanderer`, `Router`, and gains the `/fleet` endpoint and a
`follow` runner.

**Still open:**
- How people open a demo in the apps: a join code, a QR, or a tile? (`dw-demo` has an entry point to copy.)
- Ultra demo: do names come from a list you supply, and should finish times and some drop-outs be in the command?
- Staging and Production are separate processes: the service takes commands from **one** (Production). Is a second
  commander ever needed, e.g. to demo on Staging?

---

## Revision 5 (16 December 2026): a bot is a phone analog

Sean's refinement: no special position endpoint and no `/fleet`. **Each bot sends the same request a phone sends,
`POST /location`**, and the service's only endpoint is the one that receives "start this bot".

**Supersedes Revision 4's wire** (`PUT /fleet`, `PUT /bots/positions`); the rest of Revision 4 stands (server is the
brain, server allocates id and name, ambient wanders, demos follow a path, in-memory demo session).

1. **The bot's request is a phone's request.** `POST /location`, bearer token, the normal `LocationUpdate` body,
   every 15 s, `sessionId` = the casual session for ambient dots or the demo session for demo dots. The service's
   bot class mimics a phone (cadence, jitter, backoff), so a bot is the same shape of client as the apps and the
   simulator.
2. **Auth is a signed bot token, not a user token.** The server issues it inside the start command:
   `bot.<id>.<expiry>.<hmac>`, signed with a server secret, checked without a table. No account, no row.
3. **One check at the top of `LocationsController.AddLocation`:** `if (botTokens.TryMatch(Request, out var bot))
   return AddBotLocation(update, bot)`, before `userAuth`. With `Bots:Enabled` off `TryMatch` returns false at
   once, so every request takes today's path unchanged, and a bot token then gets today's `401`.
   `AddBotLocation` validates with the existing `LocationUpdateValidation`, writes to the in-memory `BotDotStore`
   (latest position, 60 s expiry) or the in-memory demo session, and returns `200` with **empty**
   `participants` and `positions`, so a bot learns nothing about anyone.
4. **The server uses the id and name from the token and its registry**, not from the body, so a bot can't rename
   itself or post as another bot.
5. **Revoking a bot is a `401`**, exactly like a signed-out phone; the service stops that bot. Bots also stop on
   their own at `until`.
6. **The service's only endpoint: `POST /bots`** (bearer `BotService:Token`, in-cluster). Body: `{ id, name, token,
   kind: "wander" | "follow", centre/minM/maxM or path/startAt/paceSecPerKm/spreadPct, persona, until }`.
   **Idempotent by id**: a repeat for a running id does nothing. The server re-sends a start if a bot it expects
   to be running has not posted for 45 s (service restarted, or the call failed). No desired-state diff, no
   heartbeat, no `GET` for the service to read.
7. **Display rules stay in the server** (Revision 4 point 5): the ambient append step reads `BotDotStore`; the demo
   session reads its own store.

**Wire summary**
```
server ──POST /bots (start this bot, with its token)──► bot-service       (server -> service)
server ◄──POST /location (a phone's request, bot token)── each bot        (service -> server, every 15 s)
admin  ──POST /admin/bots/demos──► server                                  (server then starts the demo bots)
```

**Build:** server gains `BotTokens` (issue + match), the `AddBotLocation` branch, `BotDotStore`, `BotDemoStore`, the
planner, and a `POST /bots` client with the 45 s re-send. Service loses the batch poster and the `/fleet` idea; it
gains the `POST /bots` endpoint and reuses the phone-style poster (`BotServerClient.PostLocationAsync`, minus the
register/login/start/stop calls).

**Tests that must exist:** with `Bots:Enabled` off a bot token returns `401` and `POST /location` is unchanged for
users; with it on a bot post writes **no rows** in any table and returns empty arrays; a forged, expired or
other-bot token is `401`; a bot can't change its own name or id; a revoked bot gets `401`.

---

## What the code already gives us (read 2026-11-10)

- **Grey dots are a casual feature.** `GET /casual/live` and the `POST /location` reply return `nearby` dots
  (`CasualVisibility.ForViewer`): anonymous lat/lon/heading, within 5 km of where the server last placed the viewer,
  only if the viewer **and** the dot both have "show me to people nearby" on, never within 300 m of the dot's own run
  start (unless they turned that off), stale after 10 min. A bot-dot that is a normal casual runner gets all of this
  for free, and **no client change is needed to draw grey dots**.
- **Casual reads come from one Postgres query** (`LoadCasualSnapshot`, `DISTINCT ON (runner_user_id)`, shared for
  5 s), so both servers (Staging and Production share one database) see the same dots without sharing memory.
- **Posting is `POST /location`** with a user bearer token to the fixed casual session id, after `POST /casual/start`.
  A 403 means "run closed, call start and retry once". Apps post every **15 s**.
- **Crew is mutual** (`crew_links`), made only by one-time 8-char codes (`crew_codes`), capped at `MaxCrewSize` = 50.
  Crew see each other named (nickname, else initials) at any distance.
- **Precedent for a synthetic runner:** the demo session (`EnsureDemoSession`, user `dw-demo`) is a placeholder
  account whose position is computed from the clock and never stored. Casual is different: a bot-dot must look like a
  normal poster, so it goes through the real casual write path.
- **Features are on unless an admin switches them off** (`FeatureFlags.IsOn`). A new bot switch must therefore default
  to **off** through config, not through that mechanism.
- **Deploy**: server and client are built into images and run on Tatooine (home k3s) via `server/scripts/deploy.sh`
  and `.deploy.yaml`. CI runs `dotnet restore/build/publish` and discovers .NET test projects.

---

## Decisions proposed (confirm or change)

1. **Bot-dots are marked, not disguised.** Every bot-dot is a real row with `users.is_bot = true`. The wire carries it
   (`NearbyDot.isBot`, and `isBot` on a crew member) so each client decides how to draw it. **Recommendation:** v1
   draws a bot-dot as the normal grey dot with a small robot mark when tapped (or a distinct ring), and crew practice
   runners are named "X-bot-123" with a robot badge. Reasons: a user who learns the dots were fake loses trust in every
   dot; App Store review and the privacy policy are simpler when we can say "practice runners are labelled"; and the
   "N nearby" chip is a claim about real people. If you still want them unlabelled, the server flag lets us ship the
   labels later without a data change, but the chip count must at least exclude them. *(Open question 1.)*
2. **Same repo, own pod.** Code lives in `bot-dots/` in this repo (own Dockerfile and `.deploy.yaml`, like `server/`
   and `client/`) and deploys as its own Deployment on Tatooine. A separate cluster would work but adds nothing the
   pod doesn't give us, so the default is a pod in the existing cluster (own namespace). *(Open question 2.)*
3. **~~Bot-dots are ordinary accounts using the existing API.~~ Superseded by Revision 3: no accounts, one batch `PUT /bots/positions`, in-memory.** *(Original text:)* Each registers (`/auth/register`, username prefix
   `botdot-`), logs in, calls `/casual/start` and posts `POST /location` every 15 s, exactly like a phone. No batch,
   ensure or clear endpoints: 40 bot-dots is under 3 requests a second, so batching buys nothing. The server derives
   "is a bot-dot" from the username prefix (as the simulator's `sim-` accounts are recognisable), and `/auth/register`
   refuses that prefix unless the admin bearer is sent, so people can't pose as bot-dots.
4. **~~One new endpoint only: where to spawn.~~ Superseded: `GET /bots/cells` plus `PUT /bots/positions`, both 404 when off.** *(Original text:)* `GET /admin/casual/cells` (admin bearer) returns coarse cells with live
   opted-in runners. Nothing else new is needed to get grey dots. (Practice crew, below, needs its own endpoints.)
5. **Bot-dots fill gaps, they don't replace people.** Spawn only where real nearby density is below a threshold, and
   thin out as real runners appear.
6. **Server-side privacy rules still apply.** A bot-dot is subject to the same visibility rules as a person, so a
   viewer who hasn't turned on "show me to people nearby" sees no bot-dots either (reciprocal), exactly like real
   strangers.
7. **~~Short history for bot-dots.~~ Superseded: nothing is stored, so there is nothing to purge.** *(Original text:)* At 15 s cadence, 50 bot-dots would add ~290k `location_updates` rows a day (~2M inside
   the 7-day retention) and no one will replay them. The existing hourly maintenance job (`PurgeCasualData`) deletes a
   bot-dot's positions after 1 hour instead of 7 days. No new table.
8. **Routes never come from real users' recordings.** Real people's tracks are not ours to replay as someone else.
   Sources: your own activities, OSM-derived routes, and hand-drawn GPX.
9. **Ambient bot-dots only exist in casual.** Never in a named session, never in "Happening near you", never in a race.
   Game bot-dots (see Future: games) are a separate kind that joins a session its players opted into.
10. **Look.** Initials **"XX"**, nickname **"X-bot-123"** (random number), and a distinct **bot-dot colour** (through the
    remote palette, so it can change without an app release). The colour is a label, so this is decision 1's
    "labelled" in practice. Open: grey dots stay grey with a small tell, or bot-dots get the colour even in the
    nearby layer. *(Open question 1.)*

---

## Architecture

```
                     ┌────────────────────────────┐
  phones / web ◄─────┤  dot-watcher-server        │◄──── Postgres (shared)
                     │  /casual/live, /location   │
                     │  /me/crew/*                │
                     │  /admin/casual/cells       │
                     └─────▲──────────┬───────────┘
        posts (as users) │          │ demand cells, practice requests
                     ┌─────┴──────────▼───────────┐
                     │  bot-dots service (k3s)     │  one replica, in-memory fleet
                     │  Spawner · Fleet · Routes  │  state is disposable
                     │  Movement engine · Poster  │
                     └────────────────────────────┘
```

**Server additions (superseded by Revision 3; kept for history)**
- `Bots:Enabled` (default `false`) in config. When off, the cells endpoint is 404 and the purge rule does nothing.
- "Is a bot-dot" = username starts with `botdot-`; `/auth/register` refuses the prefix without the admin bearer.
  (Alternative if you prefer an explicit column: `users.is_bot`, additive; Staging and Production share one
  database, so either must not break the older build.)
- `GET /admin/casual/cells` (admin bearer): **coarse cells only** (geohash length 6, about 1.2 km by 0.6 km;
  first shipped as length 5, about 5 km, which put bot-dots too far away to notice) holding at least one
  currently-live, opted-in casual runner, with counts of real people and bot-dots there. No user ids, no exact
  positions. This is how the service learns where to spawn without being a location store.
- Bot-dot accounts get `visible_to_non_crew = true` from the service through the existing `PUT /me/casual/settings`,
  and the `casual` feature through the existing admin features endpoint.
- Retention: `PurgeCasualData` deletes bot-dot positions older than 1 hour (decision 7).
- Client wire: `NearbyDot.isBot` (default false) and `isBot` on crew entries. Old clients ignore unknown fields. Admin
  user lists and any "active users" count exclude bot-dots.
- Kill switch: `Bots:Enabled`, plus the existing `PUT /admin/features/casual` which already stops every dot.

**Service (`bot-dots/`, .NET worker, single project + test project)**
- **Why .NET**: the CI job already builds and discovers .NET tests, `GeoMath` can be copied or shared, and the image
  is small. Node/TS (reusing `tools/simulator` movement code) is the alternative; pick one in the spike.
- **Spawner**: every 30 s, read `/admin/casual/cells`. For each cell: `target = clamp(K - realCount, 0, KMax)` (start with
  K = 3, KMax = 5; now K = 5, KMax = 6), cap total fleet (start 40, now 60), spawn up to target, retire extras (let their trip finish, don't
  respawn).
- **Route source** (see Routes): picks a route that passes through the cell, never one that starts or ends at the
  demand point, so a bot-dot never converges on a particular person.
- **Fleet**: each bot-dot = persona + route + start offset + seed. Trip length 20-60 min, then it stops and a new
  trip (new persona/route, same account, or a different one) starts later.
- **Movement engine**: pure function of `(route, persona, seed, t)`, so it is unit-testable and restart-safe.
- **Poster**: each bot-dot posts every 15 s with its own jittered offset; exponential backoff on 5xx; on 403 calls
  `/casual/start` and retries once, like the apps. On shutdown it calls `/casual/stop` for each bot-dot (the stale
  cutoff would clear them in 10 min anyway).
- **Deploy**: `bot-dots/Dockerfile`, `bot-dots/.deploy.yaml`, namespace `bot-dots` on Tatooine, one replica,
  `strategy: Recreate` so a rollout never has two instances posting. Logs to Seq (`SEQ_URL`) like the server. Add
  `bot-dots/**` to the `server-dotnet.yml` path filter.

### Making them look real

| Aspect | Approach |
| --- | --- |
| Pace | Persona: easy jogger 5:30-6:45 /km, steady 4:45-5:30, walker 11-13 /km, cyclist 2:30-3:30 /km (rare). Speed = persona mean + slow random walk, slowing on climbs if elevation is known. |
| GPS noise | 3-8 m jitter that wanders (AR(1)), never independent per sample; occasional 10-15 m excursions. |
| Heading | Course over ground from smoothed successive points, not the route bearing. |
| Stops | 5-20 s at road crossings (OSM crossings/junctions) and rare 30-90 s pauses. |
| Cadence | 15 s like the apps, with ±1 s timestamp jitter and the occasional missed sample. |
| Loops | Out-and-back or loops, not point-to-point forever. Routes that end where they began. |
| Time of day | Fewer bot-dots at 1-5 am local time; more at 6-8 am and 5-7 pm. |
| Tail | A trip ends by walking a bit slower, then `stop` (dot disappears like a real stop). |

### Routes

- **Wandering (default, replaces loops)**: a bot-dot starts a random distance (min..max, e.g. 500-3000 m) from the person it is
  for and wanders by hops: pick a target 400-1200 m ahead, route to it with plain Valhalla pedestrian costing
  (no trail preference for now), repeat, rejecting hops that leave the band or retrace ground. Proved in
  `bot-dots/spike/valhalla_wander.py` (9 walks, all stayed in band, ~6% revisit). A GPX trail later just supplies the hop
  targets. Known fix: pass the previous heading to Valhalla to stop U-turns at hop boundaries.
- **Phase A (MVP)**: a folder of GPX files shipped in the image, from your own Strava activities (Strava MCP is
  connected), hand-drawn routes, and public-domain loops, covering where people actually use the app first
  (Wellington, from the simulator defaults, then wherever the App Store analytics say). Selected by "passes within 2 km
  of the cell centre", then shifted/rotated slightly so it isn't recognisably one route.
- **Phase B**: generate loops anywhere from OpenStreetMap with a self-hosted **Valhalla** on a NZ extract, in the
  same cluster. **Trails work**: its pedestrian profile routes over `path`, `footway`, `track`, `bridleway` and steps,
  exposes costing options such as `use_tracks`, `use_hills`, `max_hiking_difficulty` and `step_penalty`, and can use
  elevation data for hill-aware pace. Quality depends on how well OSM tags the trails (NZ and DOC tracks are
  generally good). Valhalla has no round-trip mode, so the service builds loops: pick a bearing and radius, route
  out and back through two or three waypoints, and reject routes that are mostly road or cross roads more than N
  times. The persona picks the costing (trail runner prefers tracks and hills, jogger prefers paths and flat, walker
  avoids steep). The spike is done (`bot-dots/spike/`): it works, but random-bearing loops are only about a third trail-like, so the generator must score many candidates, take waypoints from trail nodes, and reject water/ferry loops. Findings in `bot-dots/spike/README.md`. Valhalla's
  map matching can also snap noisy output.
- **Never**: public tile/route APIs without a licence for this use, or any route derived from a real user's recording.

---

## Bot-crew (practice crew)

A bot-dot you can add as crew, to try the crew flow without recruiting a friend.

- **One practice runner per user**, created on demand. A `botdot-` account with `owner_user_id` and nickname "X-bot-123".
- **Server**: `POST /me/crew/practice` (signed in, `crew` feature on, no existing practice runner) creates the bot and
  the mutual `crew_links` row directly (no code, since there's no other human to redeem it). Counts toward
  `MaxCrewSize`. Removing them is the normal `DELETE /me/crew/{userId}` and deletes the bot account.
- **Sending it out**: `POST /me/crew/practice/run` asks for a trip starting ~1-2 km from the user's last known
  position (or a fixed meeting point if they aren't tracking), 20-40 min. Stored as a pending request; the service
  picks it up from `GET /admin/practice-requests` and posts the bot as a **named, visible-to-crew** runner. The crew
  list shows a robot badge and, while it is out, the usual named dot, so the user can watch, tap to follow, and so on.
- **Scenarios** (later): "runs late and stops", "drops out of signal" (satellite cadence), "low battery" using the
  existing `batteryLevel` field, and "finishes", to let users see how each looks.
- **Privacy**: a practice runner can't read the user's location; the service only receives "start a trip near cell X".
- **Clients**: a "Add a practice runner" row in the Crew screen (iOS and Android), robot badge on crew rows, and a
  Web `/watch` page is unaffected.

---

## Safety and guard rails

- Off by default (`Bots:Enabled = false`), and when on, visible only to accounts granted `bot-dots` until we widen it. Kill switch: remove the feature grant (no deploy) or flip the config.
- **Never targets a person.** Demand is cells, spawn offset and route choice are independent of the exact position.
  (The original "never starts within 1 km of a viewer" was dropped after a real run: at that distance bot-dots
  were too far away to notice. A bot-dot can now start a few hundred metres from someone, but still only ever
  from the ~1 km cell, never from a position.)
- **Never presents as someone's contact.** Grey bot-dots carry no name, ever. Named bot-dots exist only for the owning
  user's practice runner.
- **Fleet cap** and per-cell cap in config; the spawner refuses to exceed them even if demand says otherwise.
- **Data**: bot-dots write the latest position only; the live table is cleared on shutdown and by the stale cutoff.
- **Metrics/logs** (Seq): fleet size, spawns/retires per cell, post latency, last successful tick, errors. An alert
  if the last tick is older than 2 min while enabled.
- **Statistics hygiene**: admin user lists and any "active users" counts must exclude `is_bot`.
- **Legal/store**: mention practice runners in the privacy policy and store description; confirm with App Store
  guideline on simulated users before release. *(Open question 3.)*

---

## Phases and tasks

### P0: Decide and spike
- [ ] Settle open questions 1-3.
- [ ] Spike: one hand-written bot posting through the existing path (a normal account with a bearer token and
      `visible_to_non_crew`) and confirm a second phone sees it as a grey dot within 5 km.
- [ ] Pick .NET vs Node for the service.

### P1: Server (branch `bot-dots-server`) — superseded, redo from staging per Revision 3
- [ ] `BotDotStore` (in memory, 60 s expiry), `PUT /bots/positions`, `GET /bots/cells`, the append step, `Bots:Enabled` and `bot-dots` feature audience.
- [ ] Tests: off gives byte-identical live output and 404s; nothing is written to any table; audience respected; reciprocal opt-in; bots expire.

*Done on the old design (not to be merged):*
- [x] `Bots:Enabled` config; `botdot-` username rule (and refusal in `/auth/register`).
- [x] `GET /admin/casual/cells`; `NearbyDot.isBot`; `isBotDot` on the admin user list; 1 hour purge for bot-dot positions.
- [x] Tests: `BotDotApiTests`, `GeoHashTests` (admin bearer required, coarse cells only, disabled returns 404),
      `CasualVisibilityTests` (isBot flag) and the live-read tests in `BotDotApiTests` (reciprocal opt-in, switched-off
      hides), register prefix refused without admin bearer.
- [x] Docs: not needed, `docs/api-reference.html` has no casual or admin endpoints and there are no schema changes
      (bot-dots are recognised by username prefix). Config: `Bots:Enabled` (default false); see this plan.

### P2: Service MVP (branch `bot-dots-service`) — keep the movement and spawner code; replace the poster with one batch `PUT` (Revision 3)
- [x] Project skeleton (`bot-dots/BotDots.Service`, .NET 9 worker), config (`BotDots` section). Logging is console
      only; Seq is a follow-up.
- [x] Movement engine (`BotRunner`, pure) and personas, with unit tests (pace, heading, end of path, joining hops,
      GPS wobble, overlap).
- [x] Wandering by hops (`Wanderer`, Valhalla with the start heading to avoid U-turns), turning back toward the
      middle at the edge of the band. Replaces the GPX library/loops idea; a GPX trail can supply hop targets later.
- [x] Spawner against `/admin/casual/cells`; fleet cap; per-sync stagger; retire logic (unit-tested).
- [x] Poster (403 starts again and retries once, 401 signs in again), stop on finish and on shutdown.
- [x] Dockerfile, `.deploy.yaml`, README (deploy notes, Valhalla), CI workflow `bot-dots-dotnet.yml`.
- [ ] Wire the image into `release.yml`; self-hosted Valhalla on Tatooine; secret for `BotDots__AdminBearer`.
- [ ] Run against Staging with one real phone: grey bot-dots appear and go away.

### P3: Bot-crew (branch `bot-dots-crew`, PRs "Bot-dots: ...") — PARKED (needs accounts and crew rows; see Revision 3)
- [ ] Server: `POST /me/crew/practice`, `/practice/run`, `GET /admin/practice-requests`; `isBot` on crew rows.
- [ ] Service: practice trips (named, visible to crew), scenarios.
- [ ] iOS and Android: Crew row, badge, and the run/stop button; hidden when the server has no practice endpoint.

### P4: Routes at scale
- [ ] Valhalla on a NZ extract, loop generator, route quality filters, tile cache.

### P5: Tuning
- [ ] Time-of-day curve, density thresholds, persona mix, metrics dashboard, alert on stalled ticks.

---

## Future: games ("hunt the dot")

You want DW to host games where a bot-dot plays a part. That shapes the service now, even though no game is built:

- **Build the service as agents with behaviours**, not just "follow a route". A behaviour is a small strategy with
  the same shape (state in, next position out): `FollowRoute` (ambient), `Evade` (the hunted dot flees the players),
  `Chase`, `Patrol`, `Wander between checkpoints`. Ambient and practice runners are just two behaviours.
- **Game bot-dots live in a named session** that the players joined, as ordinary members through the existing session
  membership. That is a different kind from ambient bot-dots (decision 9), with a different privacy basis: players
  consented to the game.
- **Games need to read player positions** (a hunted dot that evades has to know where the hunters are). That breaks
  the ambient rule "never reacts to a person". Keep them separate: ambient bot-dots never read anyone; a game bot-dot
  may read only the positions of its own session's members, through the session endpoints, for as long as the game
  runs.
- **Real paths, not magic**: the hunted dot moves on real paths (Valhalla again), so the game is physically fair.
- **Open game questions** (own plan later): who ends the game (catch radius, timer), how a "catch" is detected
  (server-side distance, so players can't cheat), whether players see the hunted dot, how scores are stored.

---

## Open questions

1. **Labelled or unlabelled?** Recommend labelled (decisions 1 and 10): "XX" / "X-bot-123" and a bot-dot colour.
   Does the colour apply to bot-dots in the nearby grey layer too, or only to practice crew? What should the "N nearby"
   chip count?
2. **Pod in the existing cluster (recommended) or a separate cluster?** Your call; both work.
3. **Store/policy wording**, and whether bot-dots should be visible to everyone in casual or only to accounts that
   opt in to "Show practice runners" in Who can see me.
4. **Which areas first?** Wellington only (cheap GPX library), or anywhere with real users (needs P4). Do you want the
   Valhalla spike (five trail loops from a spot near you) before any server work?
5. **Does a practice runner watch the user back?** Today crew are only read by apps, so "the bot is watching you" has
   nothing to hook into until crew alerts exist.
6. **Sizing**: initial fleet cap and K (3 per cell, 40 total proposed).
