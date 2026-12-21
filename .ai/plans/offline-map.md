# Offline map: save the route's map on the phone

*DotWatcher, 21 December 2026. Status: plan only, nothing built. Open questions at the end.*

**Goal:** when a group has a GPX route, members' phones can keep the map for the area around the route, so the map
still shows where there's no signal. The organiser can tick a box so every member's phone does it on joining.
No route means nothing is saved.

## What we have

- Both phones draw the LINZ topographic vector style with MapLibre Native: iOS in `LinzMap.swift`, Android in
  `MapScreen.kt` (`maplibre = "11.11.0"`).
- MapLibre has **offline packs** built in. A pack is a style URL, a bounding box and a zoom range. MapLibre downloads
  the tiles, fonts and icons for it, keeps them on disk, resumes after a dropped connection, and the map reads from
  them when there's no signal. The map views need no changes.
  - iOS: `MLNOfflineStorage.shared.addPack(for: MLNTilePyramidOfflineRegion, withContext:)`, progress through
    `MLNOfflinePackProgressChanged` notifications.
  - Android: `OfflineManager.createOfflineRegion(OfflineTilePyramidRegionDefinition, metadata)`, then
    `setDownloadState(STATE_ACTIVE)` and an `OfflineRegionObserver` for progress.
- Separately, MapLibre already keeps an automatic cache of tiles the person has looked at (about 50 MB). That stays
  as it is. It helps a little, but it only holds what was on screen, and older tiles get pushed out.
- A group's route lives in `session_routes` (one GPX per group). Phones fetch it by invite code
  (`LocationManager.loadRoute()` on iOS).
- Group settings are columns on `app_sessions` (`visibility`, `allow_guests`, `alert_on_join`, ...). The new setting
  goes there too.

## The organiser's setting

A checkbox on the group, labelled **"Save the map on members' phones"**, with a line under it: *"When someone joins,
their phone saves the map around the route, so it works with no signal. About N MB."*

- Shown only once the group has a route. Without a route there's no area to save, so the box is hidden (or greyed
  out with "Add a route first").
- Server: `ALTER TABLE app_sessions ADD COLUMN IF NOT EXISTS save_offline_map BOOLEAN NOT NULL DEFAULT FALSE;`,
  sent with the group's details and in the join reply, set by the organiser on the group admin page and in the
  phone's group sheet.
- The server also sends a **route version** (`session_routes.uploaded_at` is enough) so phones know when the route
  has changed and the saved map needs redoing.

### "Forced" means started automatically

We can't make a phone download anything against the OS or the person. What we can do is start the download as soon
as they join, without asking, and keep it going. In practice:

- With the box ticked, the phone **starts the download on joining, on Wi-Fi or mobile data**, and shows its progress.
  The organiser has decided it's worth the data. The size is shown before they join, on the join screen.
- With the box not ticked, members get a **"Save map for offline"** button in the group sheet instead. Tapping it
  starts the same download. Nothing happens unless they tap it.
- The person can't untick the organiser's choice, but they can delete the saved map in Settings (see Cleaning up). If
  they do, the phone doesn't download it again for that route.
- If the phone is low on storage, it doesn't start and says so (the download needs the estimated size plus a margin).

## Joining with no signal

**Joining needs the server**, so with no signal at all nobody can join. The join call fails as it does today, and
there's no route to save anyway because the phone gets the route from the server. Nothing new there.

The real risk is **weak or patchy signal**: joining works (it's a few KB), but a download of tens of MB doesn't
finish before the person walks out of coverage. So:

1. **The download resumes by itself.** MapLibre packs pick up where they stopped when the connection comes back,
   while the app is running. On Android the download runs in a `WorkManager` job with a network constraint, so it
   also carries on with the app closed. On iOS it carries on while the app is open or tracking in the background, and
   picks up again the next time the app is opened.
2. **The phone tries again whenever it can.** Each time the app opens, or the group becomes active, it checks for a
   saved pack for this group and route version. If there isn't one, or it isn't complete, it starts or resumes it.
3. **It's visible.** The group sheet shows the state on one line:
   - "Saving map for offline: 40%"
   - "Map saved for offline (32 MB)"
   - "Map not saved yet: connect to Wi-Fi or mobile data" (in amber), when it's incomplete and there's no signal.
4. **The organiser can tell people to get it done early.** The help text next to the checkbox suggests joining at
   home or at registration, where there's signal, rather than at the start line. The invite link and QR work any time
   before the event.
5. **Most important tiles first.** Two packs: a quick low-zoom one first (z8–12, a few MB: the whole area, roughly),
   then the detailed one (z13–15). With poor signal they at least end up with a coarse map.

Later idea, not in this plan: the organiser's phone shares the saved map with members over Bluetooth or Wi-Fi Direct
at the start line (see `bluetooth-join.md`). It's a lot of work, so it waits until we know whether patchy signal at
joining is a real problem.

## What area gets saved

- **Track points only** (`<trkpt>`, and waypoints from `gpx-waypoints.md` once they exist).
- **Corridor, not a single box.** A straight box around a long point-to-point route is mostly land nobody goes near.
  Walk along the route and cut it into boxes about 5 km long, each padded by **2 km** either side, and merge boxes
  that overlap. Each box is one pack. A loop route usually ends up as one or two boxes anyway.
- **Zoom z8 to z15.** Vector tiles can be shown past their own zoom without losing detail, so z15 is close enough
  for walking and running. Lower than z8 is a few tiles and is usually in the automatic cache already.
- **Cap.** If the estimate goes over **150 MB** (an unusually long route), save up to z14 only and say so. The server
  works out the estimate when the route is uploaded, so the organiser sees it next to the checkbox.

### Rough size

At New Zealand's latitude a z15 tile is about 0.9 km across. A 50 km route with a 2 km corridor is about 50 × 4 km,
roughly 250 z15 tiles and about 330 across z8–15. A 50 × 50 km box would be about 4,000. Tile sizes aren't measured
yet: step 1 measures them on a real route before any numbers go in front of people.

## Cleaning up

- Each pack is tagged with the group id and route version (the pack's context/metadata).
- **New route uploaded:** the phone deletes the old packs and saves the new ones (automatically if the box is ticked,
  otherwise it shows the button again).
- **Leaving the group, or the group archived:** delete its packs.
- **Kept at most 14 days** after the group was last active, then deleted, in case the phone missed the above.
- Settings gets a line **"Saved maps: 32 MB"** with a **Delete** button, for people short of space.

## Steps

### 1. Spike (one phone, no server change)
On iOS, hard-code a route's corridor and save it with `MLNOfflineStorage`. Measure: tile count, MB, time on Wi-Fi
and on 4G, whether the map works in flight mode, and whether the LINZ style's fonts and icons come along (they
should: the pack saves the whole style). Also check that the old **6,000 tile per pack limit** inherited from Mapbox
doesn't apply to LINZ tiles in our MapLibre version.

### 2. Check LINZ's terms
Basemaps are CC BY 4.0 with an API key, but each phone downloading whole areas counts against our key. Check their
usage limits and fair-use terms for bulk/offline downloads, and ask them if unclear, before shipping.

### 3. Server
- `save_offline_map` column, in group details and the join reply, settable by the organiser.
- Route version (`uploaded_at`) in group details.
- Estimated size worked out when a route is uploaded (same corridor rules as the phones), sent with the route.
- Tests for the setting and the estimate.

### 4. Corridor maths, shared rules
The same corridor rules on iOS, Android and the server, with the same test route giving the same boxes. Small
enough to write three times; a shared test GPX and expected boxes in `tests/` keep them in step.

### 5. iOS
`OfflineMapStore`: start/resume/delete packs per group and route version, progress for the group sheet, the
checks on app open and on joining, clean-up, storage check, Settings line.

### 6. Android
The same, with the download in a `WorkManager` job (network constraint) so it carries on with the app closed.

### 7. Organiser UI
Checkbox on the group admin page (web) and in the phone's group sheet, with the size estimate and help text. Size
also shown on the join screen when the box is ticked.

### 8. Try it
A real route, phones joined on Wi-Fi, then flight mode and walk the map. Then join on weak signal and walk out of
coverage, and check the resume and the amber line.

## Not in this plan
- **Go (tracking on your own) routes.** Could get the same "Save map for offline" button later; the store from step
  5/6 would work as is.
- **The web pages.** A browser can't reliably keep this many tiles.
- **Satellite / terrain styles.** Only the topo style is saved.

## Open questions
1. **Mobile data when ticked:** download straight away on mobile data (as written), or wait for Wi-Fi and only use
   mobile data if the group starts within, say, 24 hours?
2. **Default:** off for new groups (as written), or on whenever a route is added?
3. **Size cap:** is 150 MB right, and should the organiser see a warning when their route is over it?
4. **Corridor width:** 2 km either side enough? Rogaines and adventure races leave the route a lot; those might want
   the whole box instead (an organiser option "Whole area / Along the route"?).
5. **Organiser visibility:** should the organiser see which members have the map saved (a small tick next to each
   name)? Useful for safety, but it's one more thing phones report.
