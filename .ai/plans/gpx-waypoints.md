# GPX waypoints: food, water and aid stations on the map

An organiser's GPX file can hold waypoints (`<wpt>`) as well as the track. Today every parser reads only the track
points (`<trkpt>`) and drops the rest. This draws three kinds of waypoint on the map with an icon each: **food**,
**water** and **aid station**. Any other waypoint gets an "i", and every waypoint can be tapped for its
name and description.

The server already stores and serves the uploaded GPX file whole (`session_routes`, `casual_run_routes`), so the
waypoints are already there: this is client work only.

## Decisions (17 December 2026)
- **Three kinds get an icon.** Food, water, aid station. A waypoint that matches none of them gets an "i", so the
  organiser still sees it on the map, and it can be tapped like the others. More kinds (toilet, hazard, checkpoint)
  can be added to the same table later.
- **First Aid and Medical Facility count as an aid station**: both mean "help is here", until there's a separate
  first-aid kind.
- **Icons are ours, not the file's.** GPX can't carry pictures; it carries a symbol *name* in `<sym>` (and often a
  `<type>`). We map names to our own three icons.
- **Wherever a route is drawn, its waypoints are too:** the session map (the session's route), the Go map (your own
  and your crew's routes), and the web watch and session pages.
- **Tap a waypoint for its name and description**, in the same see-through card as a message pin (from
  `map-pin-card`), with no trash can. It stays until tapped again, like a pin's card.
- **Under people.** Waypoints draw above the route line and below runners' dots and message pins, so they never hide
  a person.
- **No feature flag.** Routes aren't behind one, and nothing new is shared: the waypoints are in a file the viewer
  could already download.

## Matching a waypoint to a kind
By `<sym>` or `<type>` only: exactly one of the names below, case-insensitive, spaces and punctuation ignored. If the
two disagree, the first in the table wins. **Its name never counts** (changed 30 December 2026: a word like "water" in the
name used to set the icon). So a hand-made file that only names its waypoints shows them all as "other".

| Kind | `<sym>` / `<type>` names |
|---|---|
| Aid station | Aid Station, Aid, First Aid, Medical Facility |
| Food | Food, Food Source, Restaurant, Fast Food, Snack, Energy Gel |
| Water | Water, Water Source, Drinking Water, Sports Drink |

Where the names come from: Garmin's symbol names (also read by Gaia, CalTopo, OsmAnd and others), and the course
point types Garmin Connect writes when a course is exported (Food, Water, First Aid, Aid Station, Energy Gel, Sports
Drink).

## Look
- A 22 pt square tile, white with a 1 pt dark edge (#3C4149) and a dark glyph, so it reads as a map symbol rather than
  a person (round, coloured, initials) or a message (the red pin).
  - Water: a drop (SF Symbols `drop.fill`, Material `WaterDrop`).
  - Food: fork and knife (`fork.knife`, `Restaurant`).
  - Aid station: a tent (SF Symbols `tent.fill`). Material has no plain tent, so Android and the web draw our own
    tent glyph matched to it.
- Any other waypoint: the same tile with an "i" (`info`). It was a small dark dot until 30 December 2026, which was too
  small to notice or tap.
- Follows the Pin size setting (Small, Medium, Large), like message pins.
- The web pages draw the same four glyphs as inline SVG.

## Steps

### 1. Parsers
- [x] iOS `GpxRouteParser.swift`: also return waypoints `{ coordinate, kind, name, description }`, where kind is
  food, water, aid station or other. (The iOS app has no test target, so its matching is checked against the Android and web tests' table.)
- [x] Android `route/GpxRoute.kt`: the same, with unit tests (`app/src/test/.../route/`) for the matching table, name
  words, an unmatched waypoint (other), and a file with no waypoints.
- [x] Web `client/src/gpx.ts`: the same, with tests (`gpx.test.ts`).
- The same three sample files in both test suites (`tests/gpx/`): Garmin course, CalTopo and hand-named, all written
  by hand in those styles, plus the matching table (`kinds.json`).
- Cap at 200 drawn waypoints per route, the three kinds first. Text is shown as plain text, never markup. A
  waypoint with no name or description says "Waypoint" on its card.

### 2. iOS
- [x] Waypoint markers on `TrackingMapScreen` for the session's route and the Go routes (a map layer between
  the route line and the runners, icons in `WaypointIcon.swift`).
- [x] Tapping one opens a card with its name and description (`MessagePinCard`, without the trash can).
  It can be dragged and stays open after a restart, like a pin's.

### 3. Android
- [x] A waypoint symbol layer in `MapScreen`, added above the route line and below the runners (icons in
  `WaypointIcon.kt`, the web's glyphs).
- [x] Tapping one opens a card (`PinMessageCard`, without the trash can). It can be dragged and stays open after a
  restart, like a pin's.

### 4. Web
- [x] A waypoint layer (`useWaypointLayer.ts`) next to the route layer on every page that draws a route: `WatchPage`,
  `SessionMapPage`, `GroupAdminPage`, `GroupReplayPage`, `RouteUploadPage` and `CreateGroupPage`. Click opens a
  MapLibre popup with the name and description (as text), except while `CreateGroupPage`'s map is placing the join pin.

### 4b. Adding points on the group admin page
- [x] "Points of interest" on `GroupAdminPage`: Add, click the map, choose a kind (aid station, food, water, other), and
  give a name and details. Each can be removed; there is no editing yet.
- They are saved as `<wpt>` in the group's GPX file (`addGpxWaypoint`, `removeGpxWaypoint` in `gpx.ts`), uploaded again
  through `POST /sessions/{id}/route`, so there is no server change. The rest of the file is left as it was.
- Replacing the GPX replaces the points too; the page asks first.

### 5. Help and check
- [ ] One line in the help about waypoints: "Waypoints in a route's GPX file show on the map, with icons for food,
  water and aid stations. Tap one for its details."
- [ ] Try a real organiser's file on both phones and the web.

## Later / not now
- More kinds (toilet, checkpoint, hazard, viewpoint).
- A spoken cue when nearing an aid station (ties into [audio-cues.md](audio-cues.md)).
- Distance to the next aid station along the route.
- Adding waypoints in the app, and editing them anywhere (the group admin page adds and removes).
- Waypoints in a file with no track.

## Open questions
None. Answered 17 December 2026: First Aid and Medical Facility are aid stations; the aid-station icon is a tent;
other waypoints can be tapped too; no feature flag. Changed 30 December 2026: "other" is an "i" tile, not a dot.
