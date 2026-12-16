# GPX waypoints: food, water and aid stations on the map

An organiser's GPX file can hold waypoints (`<wpt>`) as well as the track. Today every parser reads only the track
points (`<trkpt>`) and drops the rest. This draws three kinds of waypoint on the map with an icon each: **food**,
**water** and **aid station**. Every other waypoint is ignored, as now.

The server already stores and serves the uploaded GPX file whole (`session_routes`, `casual_run_routes`), so the
waypoints are already there: this is client work only.

## Decisions (proposed)
- **Only three kinds.** Food, water, aid station. A waypoint that matches none of them isn't drawn. More kinds
  (toilet, hazard, checkpoint) can be added to the same table later.
- **Icons are ours, not the file's.** GPX can't carry pictures; it carries a symbol *name* in `<sym>` (and often a
  `<type>`). We map names to our own three icons.
- **Wherever a route is drawn, its waypoints are too:** the session map (the session's route), the Go map (your own
  and your crew's routes), and the web watch and session pages.
- **Tap a waypoint for its name and description**, in the same see-through card as a message pin (from
  `map-pin-card`), with no trash can. It stays until tapped again, like a pin's card.
- **Under people.** Waypoints draw above the route line and below runners' dots and message pins, so they never hide
  a person.
- **No feature flag.** Routes aren't behind one, and nothing new is shared: the waypoints are in a file the viewer
  could already download. (Open question 4.)

## Matching a waypoint to a kind
Case-insensitive, spaces and punctuation ignored. The first rule that matches wins, so a waypoint called "Aid
station (water and food)" is an aid station.

1. `<sym>` or `<type>` exactly one of the names below.
2. Otherwise, a word in `<name>`: "aid" → aid station, "food" or "feed" → food, "water" → water. Many organisers
   only name their waypoints, so this is what most hand-made files will need.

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
  - Aid station: a tent with a cross, or a cross in a box (`cross.case.fill`, `MedicalServices`). Pick one that
    doesn't read as "hospital" (open question 2).
- Follows the Pin size setting (Small, Medium, Large), like message pins.
- The web pages draw the same three glyphs as inline SVG.

## Steps

### 1. Parsers
- [ ] iOS `GpxRouteParser.swift`: also return waypoints `{ coordinate, kind, name, description }`, keeping only the
  three kinds. (The iOS app has no test target, so its matching is checked against the Android and web tests' table.)
- [ ] Android `route/GpxRoute.kt`: the same, with unit tests (`app/src/test/.../route/`) for the matching table, name
  words, and a file with no waypoints.
- [ ] Web `client/src/gpx.ts`: the same, with tests (`gpx.test.ts`).
- The same three sample files in both test suites: a Garmin course export, a CalTopo export, and a hand-named file.
- Cap at 200 drawn waypoints per route. Text is shown as plain text, never markup.

### 2. iOS
- [ ] Waypoint markers on `TrackingMapScreen` for the session's route and the Go routes (zIndex between the route
  line and the runners).
- [ ] Tapping one opens a card with its name and description (`MessagePinCard`, without the trash can).

### 3. Android
- [ ] A waypoint symbol layer in `MapScreen`, added above the route line and below the runners.
- [ ] Tapping one opens a card (`PinMessageCard`, without the trash can).

### 4. Web
- [ ] A waypoint layer next to the route layer on `WatchPage` and `SessionMapPage`; click opens a MapLibre popup
  with the name and description (as text).

### 5. Help and check
- [ ] One line in the help about waypoints: "Food, water and aid stations in a route's GPX file show on the map."
- [ ] Try a real organiser's file on both phones and the web.

## Later / not now
- More kinds (toilet, checkpoint, hazard, viewpoint).
- A spoken cue when nearing an aid station (ties into [audio-cues.md](audio-cues.md)).
- Distance to the next aid station along the route.
- Adding or editing waypoints in the app.
- Waypoints in a file with no track.

## Open questions
1. Should "First Aid" and "Medical Facility" count as an aid station? In a race an aid station usually means food and
   drink; first aid is medical. Proposed: yes, both mean "help is here", until there's a separate first-aid kind.
2. The aid-station glyph: a tent, a cross in a box, or the letters "AS"?
3. Waypoints that match no kind: leave them off (proposed), or draw them as a plain dot so the organiser sees
   something?
4. Should waypoints go behind a feature flag while they're tried out, as pins did?
