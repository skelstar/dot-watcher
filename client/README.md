# Client

React web app for viewing live runner positions on a LINZ topographic map, rendered with
[MapLibre GL JS](https://maplibre.org/).

## Prerequisites

- Node.js
- A free LINZ Basemaps Developer API key ([basemaps.linz.govt.nz](https://basemaps.linz.govt.nz)) — request one via the site; a Developer key gives unlimited reasonable use, vs. the limited unregistered "Standard" tier. For a shared/public app, request a Developer key rather than an individual one.

## Setup

Create a `.env` file in this directory (or copy `.env.example`):

```
VITE_LINZ_API_KEY=your_linz_developer_api_key_here
VITE_SERVER_URL=/api
```

Install dependencies (first time only):

```
npm install
```

## Running

```
npm run dev
```

The app will be available at `http://localhost:5173` by default.

## Environment variables

| Variable               | Required | Default                 | Description                                              |
| ---------------------- | -------- | ----------------------- | -------------------------------------------------------- |
| `VITE_LINZ_API_KEY`    | Yes      | —                       | LINZ Basemaps API key for rendering the topographic map (public in the built bundle, like an old Mapbox public token — coverage is NZ-only, blank elsewhere). A production build fails without it; in Docker, supply it in `client/.env` or as `--build-arg VITE_LINZ_API_KEY=...` |
| `VITE_SERVER_URL`      | No       | `/api`                  | Base URL of the dot-watcher server                       |
| `VITE_APP_VERSION`    | No       | `v-{git-sha}-beta`      | Version label shown in the client footer                 |
| `VITE_APP_UPDATED_AT` | No       | `Updated {NZ datetime}` | Build/update timestamp shown in the client footer        |

The Vite build stamps the client footer as `v-{latestCommitId}-beta · Updated {NZ datetime}`. The timestamp is generated in the `Pacific/Auckland` time zone, for example `v-c82bf5-beta · Updated 20 Jun 2026 20:52 NZST`.

## Usage

Open the app, sign in, then select an existing session, create one, or join from an invite code. Direct links such as `http://localhost:5173/SESSIONCODE` work after the signed-in user has membership for that session. Invite links use `/join/INVITECODE`: iOS opens the app with the code prefilled (universal link); everywhere else this shows a page with the code and an App Store link. `/code/INVITECODE` is the web viewer link. Crew-add links use `/crew/CREWCODE` (an 8-character code): this page only displays the code with a copy button and an App Store link, since adding someone happens in the app after a confirmation; it never calls the server. iOS will open the app for these links once `/crew/*` is added to the apple-app-site-association file, which is held until the iOS build that handles it is released.

The small layers-icon button top-right (below the "?" help button) toggles the basemap between LINZ's `topo` (contours/trails, good off-road) and `aerial` (real imagery, reads better on urban routes) styles — see `client/src/map/mapStyle.ts`.

For local development against a server on another origin, override `VITE_SERVER_URL` in `.env`, for example `http://localhost:5000`.

Public legal pages are available at `/privacy` and `/terms`. These should be reviewed before public App Store release and can be used as App Store Connect metadata URLs once deployed.

## Optional viewer sign-in

The map viewer (`/code/{INVITE}`) works anonymously. A person-icon button (your initials on a blue button once signed in) at the top of the map's right-hand button column opens a panel to sign in or create an account (`POST /auth/login`, `POST /auth/register`). The session (`{ accessToken, expiresAt, user }`) is kept in `localStorage` under `dotwatcher-auth`, shared across tabs and dropped once expired. While signed in, `apiHeaders()` sends the token as `Authorization: Bearer` on map requests; the server does not yet use it to change what a viewer sees. Code: `authStorage.ts` (storage and change notification), `auth.ts` (network), `SignInPanel.tsx` (UI). The sections below describe an older client flow.

## Auth and sessions

- Sign-in and account creation call `POST /auth/login` and `POST /auth/register`.
- The server returns `{ accessToken, expiresAt, user }`; the app keeps the access token in `sessionStorage`, clears older `localStorage` token keys, and calls `POST /auth/logout` on sign-out.
- The account settings dialog links Privacy/Terms and calls `DELETE /me` for self-service account deletion.
- After sign-in, the app loads `GET /me/sessions`. Users can open live or replay views only for returned memberships.
- Creating a session calls `POST /sessions`. The creator's own membership is stored with role `runner`; they're recorded separately as the session's owner (`app_sessions.owner_user_id`), which is attribution only and grants no extra permissions over other members.
- Joining from an invite calls `POST /session-invites/{inviteCode}/join` with an optional `role` in the request body, caller-selected rather than owner-granted: omitting it (or sending anything other than `"runner"`) joins as `viewer`, sending `"runner"` joins as `runner` outright. There is no owner-approval step, and no endpoint to list or change another member's role.
- A raw session code in the URL is only an identifier. If the user lacks membership, protected server endpoints return `403`.
- Requests include an `X-Api-Version` header via the `apiHeaders()` helper (`client/src/apiHeaders.ts`), bumped only when the web client adopts a change that could break against the server. The server may reject an outdated version with `426 Upgrade Required`; there is currently no dedicated UI for this on the web client (see `ios/README.md` for the iOS equivalent, `UpdateRequiredView.swift`).

## Live polling

While following live (not scrubbing history), the client polls `GET /locations/{sessionId}` (or the invite-code equivalent) shortly after each wall-clock boundary the phones send on — currently every 15s (`PHONE_SEND_INTERVAL_MS` in `useSessionTimeline.ts`), matching the hardcoded interval in `ios/DotWatcher/DotWatcher/LocationManager.swift`, plus a small buffer for the POST to land. This isn't independently configurable via an env var (it was, via the now-removed `VITE_POLL_INTERVAL_MS`) because it only makes sense synced to whatever interval the phones are actually sending on. When that interval becomes configurable per-race, this needs to come from the session/server rather than staying a fixed client-side assumption.

## CI

GitHub Actions runs the `Client Node` workflow for client changes. It installs dependencies with `npm ci`, runs all `src/*.test.ts` unit tests through `npm run test`, and builds the Vite app with a placeholder LINZ API key. Local agents should not run those commands unless explicitly asked.

---

## Deployment (Tatooine — home k3s cluster)

The client runs on Tatooine, a home lab k3s cluster. It is deployed via the `/deploy` skill in Claude Code, which builds a Docker image (nginx serving the Vite static build), pushes it to the local registry at `localhost:5000`, and applies k8s manifests.

- **URL:** `https://dot-watcher.skelstar.io`
- **Namespace:** `dot-watcher-client`
- **Image:** `localhost:5000/dot-watcher-client:latest`
- **Manifests:** `/home/skelstar/deployments/dot-watcher-client/k8s/manifests.yaml`

The client shares the hostname `dot-watcher.skelstar.io` with the server. Traefik routes `/api/*` to the server pod and everything else to this pod. In production, set `VITE_SERVER_URL=/api` so the client calls the server via a relative URL on the same hostname.

### First-time deploy

The `client/.deploy.yaml` drives the deployment:

```yaml
name: dot-watcher-client
port: 80
hostname: dot-watcher.skelstar.io
```

The `client/Dockerfile` installs from `package-lock.json` (`npm ci`), builds, and serves via nginx. `nginx.conf` handles SPA client-side routing with `try_files`.

> **Important:** Vite bakes env vars into the JS bundle at build time — they cannot be injected at runtime. Before deploying, copy your `.env` into `/home/skelstar/deployments/dot-watcher-client/src/`:
>
> ```
> VITE_LINZ_API_KEY=your-linz-api-key
> VITE_SERVER_URL=/api
> ```

Then run in Claude Code:

```
/deploy https://github.com/skelstar/dot-watcher.git but just deploy the app from the /client folder
```

Add the DNS record in Unifi (Settings → Routing → DNS):
`dot-watcher.skelstar.io → 192.168.1.71`

(This record is shared with the server — only one DNS entry needed for both.)

### Updating after code changes

The `.env` is gitignored. On every update it must be re-copied into the source folder before the build runs:

```bash
cp /path/to/your/.env /home/skelstar/deployments/dot-watcher-client/src/.env
```

Then run in Claude Code:

```
/deploy update dot-watcher-client
```
