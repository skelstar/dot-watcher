# Map pins: runners drop a message pin on the map

A runner presses and holds on the map in the app, enters a message, and a pin is placed there. In a named
session everyone in it sees the pin; on a Go (casual) run the runner's crew and anyone with their watch
link do. Tapping a pin shows the message. Runners get a local notification when a new pin appears near
them.

> **Behind the "map-pins" feature (12 Dec 2026).** Granted per account from the admin page's Users tab, off for
> everyone else, so the App Store build (1.6.0) has no pins. Without it, the iPhone shows no pins and can't drop one,
> and the server refuses to create one (403). Before turning it on for everyone (guideline 1.2):
> - Report (and Block) when you tap someone else's pin.
> - Pins in the privacy policy, and the "Message pins" section back in `Help.md` (taken out for now).
> - Holding the map drops a pin, and holding a dot opens Block or report: make sure they can't be confused.
> - Update the App Store review notes and age rating answers ("no messaging").

## Decisions
- Only runners can create pins (in the app). Web viewers can read only.
- Go pins outlast the run (24 December 2026): a pin stays until neither its owner nor anyone in their crew
  or active groups has been tracking for 30 minutes. Group members see it under the group's rule, only where
  they would see the owner by name. Joining a group opens the Go map, so its pins are Go pins. This replaces "deleted when the run stops" below. Pins live in
  `casual_pins`, owned by the person (cap 3 per person); `casual_run_pins` is left to older servers, which
  share the database and delete from it on stop. A watch link still ends with its run and shows only pins
  dropped during it. The Go map only opens while tracking, so after stopping you see (or delete) a lingering
  pin when you next head out.
- A Go pin dropped in a group belongs to it (26 December 2026): the server notes the one group the owner
  joined most recently (`casual_pins.group_ids`) and sends the pin only to people currently in it, the owner
  included. Crew outside the group and watch links don't get it. A pin dropped outside any group is hidden
  from anyone who is in a group, its owner and crew included; it shows again once they are in none.
- Go pins in a group take the named-session limits below (organiser 10, member 1, 50 altogether); the 3 per
  person is for pins outside a group. The server sends `pinsLeft` and `pinGroup` in `GET /casual/live`.
- Named session: pins live in `session_pins`, keyed by session. No expiry; deleted with the session.
- Go run (2026-11-12): pins live in `casual_run_pins`, on the runner's own open run. Seen by the same
  people as that run's route: the runner, their visible crew, and anyone with the run's watch link.
  Deleted when the run stops (and by the casual purge for abandoned runs). Only the runner drops pins
  on their run and only they delete them.
- One press-and-hold and one pin display in the shared iOS map shell (`TrackingMapScreen`, see
  [one-map-screen.md](one-map-screen.md)), so Go and sessions get pins together.
- No server push (APNs/FCM). New-pin alerts are local notifications fired from the existing background
  location poll, so they only work while the runner is tracking. Real push is a possible later add-on.
- Delete: the pin's creator or the session owner, from the pin's detail view (not press-hold on the map).
- Message is plain text only, max 140 chars.
- Pin limits (24 December 2026). Named session: the organiser (owner) can have 10, everyone else 1 each,
  and 50 in the session altogether. Go outside a group: 3 per person, counting pins left from
  earlier runs. They count pins on the map now, so deleting one gives it
  back. Pins already over a limit stay.
- The drop sheet on both apps shows how many are left, worked out on the phone: the allowance (copied
  into each app) less the viewer's own pins. It ignores a session's 50 altogether, so near that it can
  say there is a pin left and the server refuses. Changing a limit needs new app releases.
- No extra rate limiter for now: the pin limits bound it. Revisit if abused.

- Pin colours (26 December 2026): in a group or session your own are blue, the organiser's red, everyone
  else's dark grey, and your own stay blue when you are the organiser; the server sends `isOrganiser` on each
  pin. Outside a group a pin is the colour of its owner's dot. An opened message ends with the author's
  initials ("Water here - SK"), or in a group shown by number their whole number ("Water here - 214", the pin's
  `raceNumber`); crew still see initials.
- The organiser's pins in their group show to every member, whatever its rule, Organiser only included (26 December
  2026). A member's pin follows the rule: under No names the organiser and the member's crew in the group see it, under
  Organiser only just the organiser. The drop sheet says which.

## 1. Server (branch `map-pins-server`)
- [x] Tables `session_pins` (`id`, `session_id`, `user_id`, `display_name`, `lat`, `lon`, `message`,
  `created_at`) and `casual_run_pins` (`id`, `run_id`, `lat`, `lon`, `message`, `created_at`), both
  cascading with their parent. `SessionStore.MapPins.cs`, `Models/MapPinModels.cs`.
- [x] The pin shape is `MapMessagePin { id, author, latitude, longitude, message, createdAt, isMine,
  canDelete }`; `isMine` and `canDelete` are worked out for the viewer, so clients need no user ids.
- [x] `POST /sessions/{id}/pins` (role `runner`), body `{ latitude, longitude, message }`; `GET
  /sessions/{id}/pins` (member); tokenless `GET /session-invites/{code}/pins`; `DELETE
  /sessions/{id}/pins/{pinId}` (author or owner). Blocked users' pins are hidden both ways.
- [x] `POST /casual/pins` (409 when not out or full), `DELETE /casual/pins/{pinId}`. Go pins come back
  inline in `GET /casual/live` (and the POST /location casual response) as `pins`, and in the watch
  view (`GET /watch/{token}`) as `pins`, so no extra polling.
- [x] Integration tests: `tests/DotWatcher.Server.Tests/MapPinTests.cs`.
- [ ] CI green.

## 2. Web (`client/`)
- `usePinLayer.ts` (pattern: `useRouteLayer`): poll `GET /session-invites/{code}/pins` on a slow
  interval (about 15 s), render a symbol layer. The Go watch page reads `pins` from the watch view it
  already polls.
- Click a pin: MapLibre popup with message, author and relative time. Render as text, never HTML.
- Read-only for now: no create or delete in the browser.

## 3. iOS (`ios/DotWatcher/DotWatcher`, branch `map-pins-ios`, on top of `one-map-screen-ios`)
- [x] `MapMessagePins.swift`: the `MapMessagePin` model, `MessagePinActions` (what a map source
  supplies), the marker, the drop sheet (140-char counter) and the detail sheet (Delete when
  `canDelete`).
- [x] `LinzMapView.onLongPress` (0.5 s hold, haptic); pins are markers with zIndex 2, so a tap on one
  wins over a dot beside it. `TrackingMapScreen` draws them and owns the sheets, so both maps get pins.
- [x] Go: pins arrive with `casual.loadLive()`; `CasualStore.dropPin` / `deletePin`. Dropping needs
  to be tracking.
- [x] Session: `LocationManager.sessionPins`, loaded with `loadLatestPositions()` and then every 15 s
  while the map is on screen (skipped on satellite). Dropping needs the `runner` role and tracking.
- [x] Help.md: "Message pins".
- [ ] Device check: drop, see on the other phone, delete, author/owner rules, Go pins gone after stop.
- [ ] Local notifications for new pins near the runner. Not done: with the screen locked, the app only
  hears from the server through its own `POST /location`, whose response has no pins. Needs the post
  response to carry pins (Go: the casual reply is a `CasualLiveResponse`, so add decoding of `pins`
  there; session: add pins to the session reply), then diff ids against a persisted seen set and
  notify for a new pin within ~1 km that isn't mine.

## 4. Android (branch `android-map-pins`)
- [x] `ui/map/MessagePins.kt` (marker, drop and detail sheets), a pin layer and press-and-hold in `MapScreen`,
  a rail button, on both the Go and session maps, behind the "map-pins" feature.
- [ ] CI green.
- [ ] Device check: drop, see on the other phone, delete, Go pins gone after stop.
- [ ] Local notifications for new pins, posted from `LocationTrackingService`. Waits on the same work as iOS.

## Pin size (branch `map-pin-size`)
- [x] Small / Medium / Large in Settings, on iOS (under Dot size) and Android; kept on the phone. Medium is the
  original size. Shown only with the "map-pins" feature.
- [x] Android also gets Dot size, as on iOS (27 / 33 / 40.5 dp circle, grey dots at 90%), in an Appearance
  section. Medium is the default, so Android dots shrink a little from 35 dp.
- [ ] CI green, and checked on both phones.

## Message card (branch `map-pin-card`, 17 December 2026)
Replaces the detail sheet. Nothing about a pin shows until it is tapped (labels always on the map were mocked and
dropped). A tap opens the message in a square, 70% white card just above the pin, with slim padding (6 pt sides,
5 pt top and bottom); it stays until the pin or the card is tapped again, and any number can be open at once. The person who dropped the pin gets a trash can on
the card, which asks "Delete this pin?" first. A session owner no longer gets Delete on other people's pins (the
server still allows it). Author and time aren't shown.
Press and hold a card to drag it; let go and it stays, with a thin line back to its pin's head (let go within 16 pt of
its usual place and it goes back). The offset is in screen points, so it's the same at every zoom. Which cards are
open and where each was moved are kept on the phone (two weeks after last touched), so they come back after leaving
the map or restarting the app.
- [x] iOS: `MessagePinCard` (a map marker; `LinzMapMarker.tapArea` lets the map find taps on the card and trash can;
  `isDraggable` and `LinzMapView.onMarkerDrag` turn a hold on a card into a drag); `MessagePinCards` in UserDefaults.
- [x] Android: `PinMessageCard` over the map in `MapScreen`, kept on its pin as the camera moves, dragged after a
  long press; `PinCards` in SharedPreferences; `DeletePinDialog`.
- [ ] CI green, iOS preview, and checked on both phones.

## 5. Later / out of scope
- Snap to route: on create, snap to the nearest point on the loaded route if within ~30 m (Turf
  `nearestPointOnLine` or the Swift equivalent). Store the snapped coordinates; no server change.
- Pin categories/icons (water, hazard, cheering point).
- Real push notifications for viewers or runners not currently tracking.
- Creating pins from the web client (would need right-click or a "drop pin" button).

## Open questions
- Notification radius: 1 km proposed. Should it be configurable?
- Should pins created before a runner joined notify them, or only pins that appear while tracking?
  Proposed: only new ones while tracking.

## Verification
CI only (AGENTS.md); iOS visual check via the build-ios-simulator skill.
