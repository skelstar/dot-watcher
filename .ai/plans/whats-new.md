# Start tiles and What's new — Plan

*DotWatcher — plan, November 2026*

Goal: rebuild the start screen as a grid of tiles under the dot-watchr wordmark, starting in today's layout, add a
What's new tile that lists the changes since the version the phone last ran, and let testers rearrange and resize the
tiles. Mock-ups: [`.ai/mockups/start-tiles.html`](../mockups/start-tiles.html) (Today vs Tiles A vs Tiles B) and
[`.ai/mockups/whats-new.html`](../mockups/whats-new.html) (the list the tile opens). Related:
[`crew-feature-flag.md`](crew-feature-flag.md) (the per-account features mechanism reused here) and
[`remote-palette.md`](remote-palette.md) (the colours the tiles use, and the existing use of `X-App-Version`).

Tick boxes as work lands: `- [ ]` → `- [x]`. Per `AGENTS.md`, build/test verification is left to CI on the PR;
nothing below is verified locally. Nothing in this plan is built yet.

---

## Decisions taken

### Layout
- **The starting layout looks like today's start screen** (decided 2026-11-30, replacing Tiles B as the default).
  Everything sits on the 6-wide grid of squares, in today's order:
  - the wordmark and version as a 4x1 tile at column 0 with no background, so it looks as now (decided
    2026-11-30). It keeps its taps: the initials dot edits the name, and ten taps on the version unlock developer
    options. Being a tile, edit mode can move it later, for example to the bottom of the screen at column 1, where
    it is centred. Its content lines up with where the tile sits: left at column 0, right when it touches the right
    edge, centred in between. When 4 squares are too narrow (small phones, large text) it steps down a text size;
  - a row of 1x1 tiles right under the wordmark, pushed to the right like today's header icons: What's new, Help,
    Account, Settings. These replace the account, gear and help icons in the header;
  - Crew as a 6x1 strip (today's crew row). Its status lines ("1 new person joined", "2 invites waiting") share one
    line under the title, and its corner badge is how many of the crew are out;
  - straight under them (no gap; changed 2026-12-02, was pinned to the bottom): the group sign at 6x1 while you're
    in a group (a tile since 2026-12-02, [`group-sign.md`](group-sign.md)), Go at 6x3 (or
    "Back to the map" at 6x2 while out), any Event tiles at 6x2, then Join and Create side by side at 3x2 each,
    with short subtitles ("Invite code", "New run"). Join and Create are about 89pt tall today, between 6x1 and 6x2,
    so they share a row instead.
- **Every tile is exactly its squares** (decided 2026-12-03). Rows are always one square tall and the grid never
  grows to fit content, so every tile lines up with the grid. A look that doesn't fit steps down instead: the 4x2 Go
  sign tightens its padding, then shows the compact title and chevrons; the wordmark takes a smaller size.
- **One grid, one scroll.** Every tile, the group sign included, is on one 6-wide grid in one scroll, floating to
  the top; the spare height is left below, and a pull to refresh moves the whole screen. Tiles stay where they are
  put (see Editing the layout), and the gap between any two tiles is the grid's 8pt. (Decided 2026-12-02. First the
  bottom zone was pinned above the home indicator for thumb reach, which left a gap in the middle and split the
  screen on a pull to refresh; then the two zones shared one scroll with the group sign between them, which left
  uneven gaps around it.)
- **Tiles B stays in the mock-up** as a layout a tester can build with edit mode. It is no longer the default.
- **1x1 tiles are icon only.** Bigger tiles add a title and a short line.
- **Badges are number only.** Navy over the corner on light tiles. Go is the exception: how many of your crew are out
  is the group icon (`person.2.fill`) and the count, white on Go's navy, in its top corner (decided 2026-12-02).
- **Event tile.** Orange, shown under Go (where today's nearby signs are) when an event is nearby. Allowed sizes 4x2 or
  6x2.
- **Light only**, matching #347 (the first cut drops the Appearance setting).

### Account and Settings
- **Two screens instead of one.** Today one sheet (`AuthSheet.swift` on iOS) is titled Settings when signed in and
  Account when signed out, and mixes the two. It splits into:
  - **Account** (person icon, the user's initials): about you, needs you signed in. Who you're signed in as, crew
    name, blocked users, sign out, delete account. Signed out, it's the sign-in / create account form.
  - **Settings** (gear icon): about this phone, works signed out. Map dot size, satellite alerts and sound, developer
    options, legal.
- **Fixes the signed-out gap:** dot size is hidden today when signed out, because it sits inside the signed-in branch.
- Appearance (theme) is not carried over: the first cut is light only (#347).

### What's new
- **The tile is always there.** It never hides; only its count badge comes and goes.
- **The count is the changes since the version the phone last ran.** The phone keeps its last-run version locally
  and asks the server for notes; the badge shows how many are newer than that version.
- **Opening the list clears the count**, until the next update that has notes.
- **The list always has something in it.** It shows recent versions, newest first, with the ones that are new since
  the last-run version marked. So the tile is still useful when there is no count.
- **Fresh installs get the tile but no count** (no previous version on the phone).
- **Notes are tagged Both / iOS / Android.** Version numbers are shared across platforms (both apps are 1.4.x).
- **Notes are written in a new What's new tab on `/admin`.**
- **The list** is grouped by version, newest first, as in `whats-new.html`.

### Editing the layout
- **Editing ships, but only for testers.** It sits behind a per-account feature flag, `tile-edit`. Everyone else gets
  the fixed starting layout (today's look).
- **The layout is saved on the phone only**, not on the account. It is lost on reinstall or a new phone; that is
  acceptable for a small, low-stakes setting. Syncing it to the account can come later if anyone asks.
- **Interaction as in the mock-up.** Press and hold a tile (or tap Edit tiles) to enter edit mode and select it. A round
  handle cycles through the tile's allowed sizes. Drag the selected tile to move it (a drag anywhere else scrolls,
  decided 2026-12-03); dashed slots show where tiles can go and the landing
  spot is highlighted. Tiles that are covered move to the first free space; nothing else moves, so gaps the person leaves stay
  (decided 2026-12-02: a tile in the top left and one in the bottom right stay there). Done (or a tap
  on empty space) finishes. Reset puts the starting layout (today's look) back.
- **Allowed sizes and looks:** see the tile library below. The handle only offers the sizes listed there.
- **The flag gates only the editing.** The layout never leaves the phone, so the server has nothing to block. Hiding
  the controls is the whole gate.
- **Signed-out users never get edit mode**, because the flag belongs to an account.
- **Losing the flag keeps the layout.** A tester taken off the flag keeps seeing their saved layout but can no longer
  edit it. (Proposed; confirm.)

### Tile library

Every kind of tile, the sizes it may take, and what it shows at each. Sizes are columns x rows of grid squares.
The **bold** size is the starting layout's. This table is the spec; once edit mode is built, the register the
apps actually read is a table in code on each platform (`TileLibrary` on iOS and on Android). Change both apps and
this table together.

| Tile | Starting spot | Sizes | What it shows |
|---|---|---|---|
| Wordmark | x0 y0 | **4x1** | The wordmark and version, no background. Lines up left at x0, right against the right edge, centred between (x1, for the bottom of the screen). Steps down a text size when it doesn't fit. Keeps its taps (initials dot: edit name; version x10: developer options). |
| Status | x4 y0 | 1x1, **2x1** | Whether the app is tracking; tapping does nothing. 2x1: one centred word on rounded (8pt) corners, "ready" in bold green on light green (#CDEBD6, about as dark as the cream) or "tracking" in white on red. 1x1: a dot on the small tiles' cream, green for ready or red for tracking. The red pulses and glows, still under Reduce Motion. Hidden while signed out. Decided 2026-12-03. |
| What's new | x2 y1 | **1x1**, 2x2 | 1x1: sparkle icon. 2x2: icon, "What's new", "6 changes" or "Recent changes". Count badge at both sizes. |
| Help | x3 y1 | **1x1**, 2x2 | 1x1: "?". 2x2: "?", "Help", "How it works". Opens the help sheet (iOS today; Android gets the same). |
| Account | x4 y1 | **1x1**, 2x2 | 1x1: initials dot (person icon signed out). 2x2: the same, "Account", and "Your account" signed in or "Sign in" signed out. |
| Settings | x5 y1 | **1x1**, 2x2 | 1x1: gear. 2x2: gear, "Settings", "This phone". |
| Crew | x0 y2 | 2x2, 4x2, **6x1** | The small tiles' look at every size (cream, no frame, navy text, square corners), like Help; decided 2026-12-01, replacing today's system-grey rounded card. No 1x1: too small for a crew. 2x2: up to 3 faces, "Crew", "2 of 5 out". 4x2: up to 5 faces, "Crew", "2 of your crew are out". 6x1: today's row (4 faces, +N, "Your crew", chevron), with new people and waiting invites on one line under the title. Badge at every size: how many of the crew are out (decided 2026-11-30). A second badge, in the accent, beside it at every size: new people plus waiting invites (decided 2026-12-01; below 6x1 it is the only sign of that news, which is written out in full in the crew sheet). |
| Go | x0 y4 | 2x2, 4x2, 6x2, **6x3** | 2x2: "go" and chevrons. 4x2 and up: "go", "Hold to start", chevrons; only 6x3 has the sand bar. Hold to start at every size, the title the same size from 4x2 up. Crew out: the group icon and the count, white, top right, at every size. |
| Back to the map | Go's spot | Go's sizes | Takes Go's place while out on Go: the orange sign with a drawn slice of map (not the real route) and "back to the map", on two lines where one doesn't fit. One row shorter than Go at 6x3 (6x2). At 2x2: the map fills the tile, with Go's nudging chevrons in the corner and no words (decided 2026-12-03). Status says "tracking", so this doesn't. Not its own entry in the saved layout. |
| Event | x0 y7 | 2x2, 4x2, **6x1**, 6x2 | One nearby run: 6x1 is a pin, its title and the join arrow; 2x2 a pin and its title; 4x2 eyebrow, title and icon; 6x2 adds the subtitle or "Organised by" and the dot. Tapping joins. Several runs, at every size: one tile with the count ("3 runs nearby") and a single chevron; tapping opens a 6x1 row for each run under it and again closes them, and it is closed each time you come back (decided 2026-12-03). Also covers the placeholder and "Find runs near you". |
| Join | x0, under the last event | 1x1, 2x2, **3x2**, 4x2 | 1x1: enter icon. 2x2 and 3x2: icon in the corner, "join", "Invite code". 4x2: "join", "Enter an invite code". |
| Create | x3, beside Join | 1x1, 2x2, **3x2**, 4x2 | As Join, with the plus icon, "New run" (2x2, 3x2) or "Set up a new run for others" (4x2). Only when the account can create. |
| Group sign | x0 y3 | 2x2, 4x2, **6x1**, 6x2 | Only while you're in a group; while you aren't, its rows close up and the tiles under it move up. 6x1: group icon, the group's name, gear. 4x2: "group", its name, gear. 2x2: group icon, its name on two lines. In several groups these say how many ("3 groups") and open the list of your groups, where you leave one or change one you organise; one group opens its own sheet. 6x2: every group on its own row with whose it is; each group after the first adds a whole row. No size shows the time left (decided 2026-12-03); the sheets do. |

Rules that go with the table:
- **Tiles that come and go keep their spot.** Go (no casual), Create (can't create), Crew (no crew), Event (nothing
  nearby) and the group sign (not in a group) don't leave an empty band when missing: a row left empty only because of them closes up, and the tiles
  under it move up, while they're missing. The saved layout doesn't change, so when they come back everything is
  where the person put it. Holes beside other tiles, and rows the person left empty, stay.
- **Events share one slot.** The saved layout has one Event entry. Several runs nearby are one tile that opens rows
  under it, pushing the tiles below down while it's open. Runs change all the time, so saving a spot per run wouldn't
  mean anything.
- **What's saved:** one entry per tile, `{ id, x, y, w, h }`, with a version number for the format (2). On load,
  unknown tiles are dropped, new tiles (from an update) go to their starting spot or the first free space, and a size
  that's no longer in the table goes back to the starting size. Version 1 had a `zone` per tile with each zone's rows
  from 0; it loads with the bottom zone's tiles under the top zone's, and the group sign gets new rows above Go.
- **Every tile is exactly its squares**, as in Layout: a look that needs more height steps down, the grid doesn't grow.
- **Small phones keep small squares.** On a 320pt-wide phone (iPhone SE) a 1x1 tile is about 41pt, a little under
  Apple's suggested 44pt tap target. Accepted (2026-11-30): the grid doesn't grow its squares to 44pt.

---

## Server

### S1. Feature flag
- [ ] Add `TileEdit = "tile-edit"` to `Features` in `server/FeatureFlags.cs` and to `Features.All`.
- [ ] Testers are granted it with `PUT /admin/users/{userId}/features`. Login, register and `GET /me` already return
      each account's features; no new route.
- [ ] Add a toggle for `tile-edit` to the users list on `/admin` if the existing features UI doesn't pick it up from
      `Features.All`.

### S2. Release notes storage
- [ ] `release_notes` table, created with the idempotent pattern in `SessionStore.cs`: id, version (e.g. `1.4.2`),
      platform (`both` / `ios` / `android`), text, sort order, created at. Additive, so older builds never see it
      (Staging and Production share the database).
- [ ] Version comparison is numeric per part (`1.4.10` > `1.4.9`), not string order.

### S3. Reading notes
- [ ] `GET /whats-new?since=<version>`: notes up to the caller's own version (from `X-App-Version`), filtered to the
      caller's platform plus `both`, grouped by version, newest first, limited to recent versions. Each version says
      whether it is newer than `since`, and the response carries `newCount` (notes newer than `since`). Works signed
      in or out.
- [ ] No `since` (fresh install) → `newCount` 0, the list still returned.

### S4. Writing notes (admin)
- [ ] `GET` / `POST` / `PUT` / `DELETE /admin/release-notes`, admin bearer, like the other admin endpoints.
- [ ] Tests in `tests/DotWatcher.Server.Tests` for the version filter, the platform filter and ordering.
- [ ] `docs/api-reference.html` and `server/README.md` updated.

## Admin web (`client/src/AdminPanel.tsx`)

- [ ] What's new tab: list notes by version, add/edit/delete, choose Both / iOS / Android. A preview drawn like the
      phone's list.

## iOS

- [x] Tile start screen in SwiftUI, starting in today's layout (see Layout), replacing today's header icons and start
      signs in `ContentView.swift`. Uses the remote palette. Account's tile shows signed out too (it opens sign-in);
      today's header hides the account icon when signed out. Grid in `StartTiles.swift` (`StartTileGrid`,
      `IconTile`, `TileBadge`); Join and Create as `SignTile` in `LandingSigns.swift`. Branch
      `start-tiles-today-layout`, not compiled locally.
- [x] Split `AuthSheet.swift` into an Account sheet and a Settings sheet as described in Decisions; Settings opens
      signed out. (Done on iOS: `SettingsSheet.swift` holds dot size, notifications, developer options and About, none
      behind sign-in; `AuthSheet` is Account only. Checked 2026-12-01.)
- [ ] Badges: crew-out count on Go, counts on other tiles where the mock-up shows them.
      - [x] Go: crew-out count in the tile's top corner, the group icon and the number in white (`goCountInk`: Go's
        ink instead where white wouldn't stand out on a server palette).
- [x] Event tiles under Go (6x2) when an event is nearby: today's nearby signs, placed on the grid.
- [ ] What's new: the 1x1 tile is always shown. Store the last-seen version; on launch, fetch
      `GET /whats-new?since=…` and show `newCount` as the badge when it is above 0. Opening the list records the
      current version as seen, which clears the badge. Fresh installs record the version without a badge.
      - [x] The tile (2026-12-01, branch `start-tiles-go`, not compiled locally): `TileKind.news` at x2 y1, 1x1
        (sparkle) and 2x2 ("What's new", "Recent changes"). Tapping does nothing and there's no badge yet. Shown
        outside edit mode only to testers (`tile-edit`) until the list behind it works.
- [ ] Edit mode, shown only when `tile-edit` is in the account's features: hold to select, size handle, drag with
      slots, pack upward, Done, Reset. Layout saved in `UserDefaults`.
      - [x] First cut (2026-11-30, branch `start-tiles-today-layout`, not compiled locally): `TileLibrary.swift`
        holds the library, the saved layout (`TileLayoutStore`, checked on load), the packing and the edit model.
        Entered from Settings ("Edit start screen", testers only), not by holding a tile: holding Go starts a run,
        and the hold gesture on buttons needs trying on a phone first. Tap selects, the handle steps through sizes,
        drag moves the tile anywhere on the grid with a dashed slot, Done and Reset in a bar across the top. While
        editing, every tile shows, the ones hidden today faded (Create without "create-groups", no crew, nothing
        nearby as a sample event tile).
      - [x] Server: `tile-edit` in `Features.All`; admin label "Tile editing".
      - [x] Crew tile (2026-12-01, branch `start-tiles-crew`, not compiled locally): `CrewTile` in
        `CrewViews.swift` replaces `CrewRow`, in the small tiles' look at 6x1, 2x2 and 4x2, with the news badge
        (`TileBadge` style `.accent`) beside the crew-out badge. Faces stay in crew order: live positions carry no
        user id to tell which members are out. Demo scenes `crewSmall` and `crewWide`.
      - [x] Go tile (2026-12-01, branch `start-tiles-go`, not compiled locally): 2x2 added (title and chevrons,
        hold to start); the sand bar only at 6x3; the crew-out count (group icon and number) at every size.
        "Back to the map" at 2x2 is the orange sign with only a return arrow (`SignIcon.back`,
        `BackToMapIconTile`), decided 2026-12-01; the words are spoken. Demo scenes
        `goSmall` and `goWide`.
      - [x] Every size in the library has a look (2026-12-01): What's new, Help, Account, Settings 1x1 and 2x2; Crew
        6x1, 2x2, 4x2; Go 2x2, 4x2, 6x2, 6x3; Event 4x2, 6x2; Join and Create 1x1, 2x2, 3x2, 4x2; Wordmark 4x1. Join and
        Create's 1x1 is the icon alone in the frame; their 2x2 is the 3x2 sign made smaller (`SignTile.Size`).
      - [x] One grid (2026-12-02, branch `start-tiles-one-grid`, not compiled locally): `TileZone` is gone, every tile
        is on one `StartTileGrid`, and the group sign is `TileKind.group` (6x2 at x0 y3, only while you're in a group).
        Saved layouts are version 2 (`{ id, x, y, w, h }`); version 1 loads with the bottom zone under the top, and
        the group sign gets new rows above Go. In edit mode with no groups it shows a sample to place.
      - [x] Enter edit mode by holding a tile (not Go), as in the mock-up (2026-12-02, branch `start-tiles-go`,
        not compiled locally; testers only, with a haptic; the Settings entry stays). Needs trying on a phone: a
        hold mustn't also open the tile when the finger lifts.
      - [ ] VoiceOver: select and "Change size" work; moving a tile has no VoiceOver action yet.
- [x] Tiles stay where they're put, and tiles that come and go close only their own empty rows (2026-12-02,
      branch `start-tiles-go`, not compiled locally): `TilePacking.settle` no longer slides tiles up, and
      `TilePacking.closeRows` closes rows left empty by a missing tile when drawing.

## Android

- [ ] Same as iOS, in Compose, in four PRs: [`android-start-tiles.md`](android-start-tiles.md).

---

## Open questions

- Losing the flag: keep the tester's saved layout (proposed) or reset to the starting layout?
- How many recent versions the list shows when nothing is new (proposed: the last five).
- Until What's new is built, does the icon row ship with three tiles (Help, Account, Settings)? (Proposed: yes.) The tile
  now exists but only testers see it, so for everyone else the row is still three tiles.
- Android's equivalent of `AuthSheet` and what it holds, to confirm the split matches iOS.
