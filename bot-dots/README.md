# Bot-dots service

Makes robot runners for DotWatcher, for demos and tests. A bot does what a guest's phone does: it joins a group that
allows guests, starts a Go run, posts a position every 15 s, walks a route, stands still at the end, then stops.
The server knows it as a flagged guest (`is_bot`), so the group sees it like anyone else, and the server deletes it
soon after it stops. Plan: [`.ai/plans/bot-dot-army.md`](../.ai/plans/bot-dot-army.md), revision 6.

## Make a bot

`POST /bots` with `Authorization: Bearer <BotDots__ServiceToken>`:

```json
{
  "botId": "ridge-1",
  "type": "route",
  "initials": "RJ",
  "joinCode": "ABC123",
  "gpx": "<gpx>...</gpx>",
  "paceSecPerKm": 360,
  "spreadPct": 5,
  "startAt": "2026-12-20T08:00:00Z",
  "endStillSeconds": 120
}
```

| Field | Notes |
| --- | --- |
| `botId` | Yours. Sending it again while the bot exists does nothing, so it is safe to retry. 1 to 40 letters, digits, dashes. |
| `type` | `route` only for now. `wander` and `follow` are planned. |
| `initials` or `raceNumber` | What the group shows. Initials are 1 or 2 letters; a number is for a group shown by number. `name` is optional. |
| `joinCode` | The invite code of a group that allows guests (an admin sets `allowGuests`). Left out, the bot joins no group and needs no initials: accounts granted `see-bots` see it as a person nearby. The `guest-join` switch must be on either way. |
| `gpx` | The route: track points, or route points if there are none. |
| `paceSecPerKm` | 360 is 6 minutes per km. `spreadPct` (0 to 30) nudges it by a fixed amount per `botId`, so a crowd doesn't move in step. |
| `startAt` | Default now, at most 24 h ahead. The bot joins a minute before, not earlier, because the server deletes a bot that sits quiet. |
| `endStillSeconds` | Default 120. |

Other calls: `GET /bots` lists them with their status; `DELETE /bots/{botId}` stops one (it leaves the map at once).
`GET /healthz` needs no token.

A bot that can't join (a group that needs an account, a wrong code) shows as `Failed` in the list, with the reason.
If the server has deleted a bot, it shows as `Stopped`. A restart of this service forgets its bots: send the
instruction again and the bot rejoins where the clock says it should be.

## From the admin page

The admin page has a **Bots** tab: pick a group that allows guests (or “No group”), give initials (or a race number), pace, spread, start
delay and end stand, choose a GPX file, and send. Below it the running bots are listed with their status (a refused
join shows the reason) and a Stop button. The server only relays to this service (`/admin/bots`, behind the admin token),
so it needs two settings where it runs: `Bots__ServiceUrl` (this service's in-cluster address, such as
`http://dot-watcher-bot-dots.dot-watcher-bot-dots.svc.cluster.local:8080`) and `Bots__ServiceToken` (the same value as
this service's `BotDots__ServiceToken`). Unset, the tab says the service isn't set up.

## Configuration (`BotDots` section, or environment `BotDots__Name`)

| Setting | Default | Notes |
| --- | --- | --- |
| `ServerUrl` | `http://localhost:8080` | Production is the only server. |
| `ServiceSecret` | (required) | Must equal the server's `Bots:ServiceSecret`. From a secret, never a file. Unset on the server means bots are off. |
| `ServiceToken` | (required) | Callers of `POST /bots` send this as a bearer token. From a secret. |
| `MaxBots` | 20 | Bots running at once; more get 429. |
| `PostIntervalSeconds` | 15 | |
| `JoinLeadSeconds` | 60 | |

## Running locally

Start the server (`start-local.ps1`; `appsettings.Development.json` sets `Bots:ServiceSecret` to `dev-bot-secret`), then:

```
./bot-dots/try-local.ps1
```

It switches on `guest-join`, makes a test group that allows guests, starts the service in its own window and sends one
bot on a 1.5 km route. It prints the group's code: join it in the app, the simulator or the web client to see the
bot. `-Meters`, `-Pace`, `-Lat` and `-Lon` change the route.

The service doesn't have to run next to the server. To post to another server (production, say) from your machine:

```
./bot-dots/try-local.ps1 -ServerUrl https://dot-watcher-server.skelstar.io -Secret <its Bots:ServiceSecret> -JoinCode <a test group's code>
```

That server needs the bot-dots server change, its `Bots__ServiceSecret` set, `guest-join` on, and the group set to allow
guests. The bot lasts only while your service window is open. It is a real group: use a test one.

## Deploying (Kraken)

Its own deployment, **one replica, `strategy: Recreate`**. `.deploy.yaml` has no hostname, so nothing outside the
cluster can reach `POST /bots`; the two secrets come from the cluster's secrets. `release.yml` builds its image (`ghcr.io/skelstar/dot-watcher-bot-dots`) with the server and client and
lists it in `release.json` as the `bot-dots` part, so Kraken deploys all three together. Its manifest is
`bot-dots.yaml` in Tatooine-Configuration's `deployments/dot-watcher/k8s`.

### Checklist for going live

1. Make two random secrets (for example `openssl rand -hex 32`): **A** (shared) and **B** (the service token).
2. Server: set `Bots__ServiceSecret` to **A** where its other secrets are set, and redeploy it. It must include the
   bot-dots server change (#587), so release `staging` to `main` first. Unset means bots are off.
3. Service: deploy the `bot-dots/` folder with `BotDots__ServiceSecret` = **A** and `BotDots__ServiceToken` = **B**, both
   as secrets, one replica.
4. Admin: switch on the `guest-join` feature, and turn on `allowGuests` for a test group.
5. From inside the cluster, `POST /bots` with `Authorization: Bearer <B>` (see above). Try a small test group first.

