# Group admin page — Plan

*DotWatcher, 17 December 2026. Status: built on branch `group-admin` (uncommitted), run locally; not pushed.*

**Goal:** a page for a group's organiser at `/group/admin/{invite-code}`. Sign in, then see the runners' bib numbers on
a map and a table of runners. Nothing more for now.

## What it is not

- **Not a registration system.** The organiser keeps their own entry list elsewhere, or types names in as the event
  runs. We don't store a roster, don't check anyone against one, and don't gate joining.
- **Not a new organiser screen.** [`OrganiserPage.tsx`](../../client/src/OrganiserPage.tsx) at `/organise/{sessionId}`
  already does most of this (sign-in, entrants list, map with last positions, remove a runner, free a bib). This page is
  the same thing reached by invite code, plus a GPX upload. It stays generic: any group, any kind of event.

## Names form (added after the first slice)
A small form on the page: bib and name, Add. It is a label list, not a registration system: it never decides who
can join. A runner's own name wins; otherwise the table shows the organiser's name for their bib. A name whose bib
nobody has joined with shows as "Not joined". Each row with a bib has an Edit button that opens a dialog to set,
change or remove the name (the bib itself is fixed).
- Server: `group_roster (session_id, race_number, name)`; owner-only `GET /sessions/{id}/roster`,
  `PUT /sessions/{id}/roster/{number}` (add or replace; bib tidied like a join's, name 1-40 characters),
  `DELETE /sessions/{id}/roster/{number}`. 404 for anyone but the organiser, 401 signed out. Up to 2000 names.
- Short name: each entry can carry an optional short name (up to 12 characters). A tapped map label shows it, or the
  first word of the name when there is none. The table always shows the full name.
- Still out: matching on join, gating joins, CSV import.

## What the page shows

1. **Sign-in.** Reuse `SignInPanel` and `useAuthSession`. Signed out, the page shows only the sign-in form (no group
   name, no data). Only the group's owner gets in; anyone else sees "Not found", as `/organise` does today.
2. **Map.** One marker per runner with a position, labelled with their bib (or initials if the group isn't shown by
   number). Fits to the runners, or to the route if there are no positions yet. Polls every 30 s, as the organiser page
   does.
3. **Table.** One row per runner: bib, name (if they gave one), state ("Sharing · 10 s ago", "Not seen · 18 min",
   "Not started", "Stopped"), last seen. Same data and wording as the organiser page (`entrants.ts`). Not-seen first.
   Tapping a row centres the map on them.
4. **Route.** A GPX file picker. Uploads, then draws the route on the map (`useRouteLayer`, `parseGpxCoordinates`).
   Shows "Replace" and "Remove" once one is loaded.

## Decisions

- **URL is the invite code, upper-cased,** like `/code/{CODE}` and `/join/{CODE}`. The code is not a secret that grants
  access; the sign-in is. Anyone with the link who isn't the owner learns nothing.
- **Names come from the runners.** Runners already give a name or initials when they join. No name field for the
  organiser in this slice. If they need one later, the smallest step is renaming a runner in the table, not a roster.
- **Separate page, no extraction.** `OrganiserPage` only has a small map per row, not an overview map, so the new
  page has its own map and table and reuses `stateWords` from `entrants.ts`. `/organise/{id}` is untouched (the iOS
  Groups tab links to it, and admins reach it with the admin token). Fold the two together later if it earns it.
- **The admin can use this page for any group** (changed 22 December 2026; it was organiser-only at first). Signed in on
  `/admin` in the same tab, they see it and can change names and the route, as the organiser can. The Groups tab links
  to it.

## Work

### 1. Server
- `GET /group-admin/{inviteCode}` → `{ sessionId, name, shownBy, hasRoute }`. Owner only. Not signed in: 401. Not the
  owner, no such code, casual or demo session: 404 (so codes can't be probed). Looks up by `invite_code` in
  `app_sessions`, then `IsGroupOwner`.
- Nothing else new. The page then uses the existing owner-checked endpoints with the returned `sessionId`:
  `GET /sessions/{id}/entrants`, `POST` and `DELETE /sessions/{id}/route`, `GET /session-invites/{code}/route`.
- Route upload today accepts any session member. That is wider than "organiser only" but is existing behaviour and is
  not changed here. Note it in the PR.

### 2. Web
- `App.tsx`: `parseUrl()` gets `parts[0] === 'group' && parts[1] === 'admin' && parts[2]` → `groupAdminCode`. It doesn't clash
  with `/admin` (different first segment); it just has to sit above the landing fallback.
- `GroupAdminPage.tsx` (new): sign-in gate, calls the lookup, then renders the shared map and table plus the route
  picker.
- nginx needs no change (`try_files … /index.html`).

### 3. Tests
- Server (xunit, in the existing test project): owner gets 200, other user 404, signed out 401, unknown code 404, casual
  and demo codes 404.
- Client (vitest): `parseUrl` for `/group/admin/abc123` → `ABC123`; table ordering and wording already covered by
  `entrants.test.ts`.
- Verification is left to CI per AGENTS.md. Manual check after deploy: sign in as the owner, see the map and table, upload
  a GPX, sign in as someone else and get "Not found".

## Out of scope (later, if wanted)
- Gating joins to rostered bibs.
- Link to this page from the iOS and Android group screens.
- Download the table as CSV.
- Making route upload owner-only.

## Done when
- `/group/admin/{code}` shows the sign-in form to a signed-out visitor and nothing about the group.
- The owner sees bibs on a map and a table of runners, and can upload or remove a GPX route.
- Everyone else gets "Not found".
- `/organise/{id}` behaves exactly as before.

## Replay

`/group/replay/{invite-code}`: the owner signs in and watches the group in the session map's player, ended or not.

- **Who sees what.** The owner, and the admin for any group (the admin Groups tab has a "Replay" link, using the token
  already signed in there). Everyone else gets "Not found". Everyone who tracked while in the group is in it, under
  every "who can see whom" rule.
- **What's in it.** Each member's Go positions from when they joined until they left, or the group ended or ran out of
  time, plus anything sent to the group itself. Anyone blocked either way with the owner is left out.
- **Server:** `GET /group-admin/{code}/recording/meta` and `/recording` (`since`, `until`), built when asked from the
  stored positions. Nothing new is stored.
- **Limits.** Positions are purged after 7 days as before, so the replay goes with them. Someone who leaves and joins
  again has only the later stretch, as `joined_at` is overwritten.
