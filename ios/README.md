# iOS

Native Swift app that signs in with a Dot Watcher account and sends GPS positions to the server while tracking. Runners join a session, start tracking, and appear as dots on the web viewer map.

---

## Build configurations

Three Xcode build configurations control which server the app talks to:

| Configuration | Target | API URL |
| --- | --- | --- |
| **Debug** | iOS Simulator | `http://localhost:8080` |
| **Device** | Physical device (via USB) | `http://jakkuu.local:8080` |
| **Release** | TestFlight / App Store | see below |

Switch between them by changing the active scheme in Xcode's toolbar:

| Scheme | Run on | Server |
| --- | --- | --- |
| **DotWatcher** | Simulator | local server, `http://localhost:8080` (Debug configuration) |
| **DotWatcher (Device Local)** | Your iPhone | local server, `http://jakkuu.local:8080` (Device configuration) |
| **DotWatcher (Device Prod)** | Your iPhone | Production, real data (Device configuration; the scheme's run environment variables override the URLs) |

The API base URL is set in `DOTWATCHER_API_BASE_URL` (build setting) and read by the app at runtime from `DotWatcherAPIBaseURL` in `Info.plist`. In a Debug or Device build, a `DOTWATCHER_API_BASE_URL` / `DOTWATCHER_WEB_BASE_URL` environment variable in the scheme's Run action wins over the build setting. A scheme pointing at a server that doesn't exist (an old Staging scheme did this) shows up as "Network error." or a sign-in that never works.

### SweetPad (VS Code)

[SweetPad](https://sweetpad.hyzyla.dev) uses the same schemes, and runs each with the scheme's own build configuration and environment variables, on the Simulator and on a device. Pick one with **SweetPad: Select Xcode scheme** and leave `sweetpad.build.configuration` unset. If you ever pick a configuration by hand (**SweetPad: Select build configuration**), that pick sticks to the scheme and wins over the scheme's own one.

### Release: TestFlight and App Store

TestFlight and App Store builds are both archived from the same **Release** configuration and both use Production (`DOTWATCHER_API_BASE_URL` → `https://dot-watcher.skelstar.io/api`). There is no Staging server, so a TestFlight build sees real data. Any scheme can archive: they all archive with Release.

To upload without a Mac, run the **iOS TestFlight** workflow (`.github/workflows/ios-testflight.yml`) from the Actions tab on any branch, or push an `ios-v*` tag. It archives, signs with an App Store Connect API key and uploads to TestFlight; submitting for review stays manual. The secrets it needs are listed at the top of the workflow; [docs/ios-testflight.html](../docs/ios-testflight.html) explains setup, version and build numbers, and what to do when an upload is refused.

### Physical device setup

**DotWatcher (Device Local)** needs the server and web client to listen on all interfaces so the phone can reach them over WiFi. `start-local.ps1` already does this, so start them with it as usual. If you run the server by hand instead, bind it the same way:

```bash
cd server
dotnet run --urls "http://*:8080"
```

`Info.plist` contains an App Transport Security exception for `jakkuu.local` so plain HTTP is allowed on Device builds. The phone and Mac must be on the same WiFi network.

---

## Map (LINZ basemap)

Both map screens (the session map and the casual map) draw LINZ Basemaps' `topographic-v2` vector style with [MapLibre Native](https://github.com/maplibre/maplibre-gl-native-distribution). That is the same basemap the web client (`client/src/map/mapStyle.ts`) and the Android app use. Coverage is New Zealand only: outside NZ the map is blank. The map code lives in `LinzMap.swift`. MapLibre comes in as a Swift package, which Xcode fetches the first time the project opens.

The style needs a LINZ developer API key: the same key as the web client's `VITE_LINZ_API_KEY` and Android's `LINZ_API_KEY`. It is kept out of git:

1. Copy `DotWatcher/Config/Secrets.xcconfig.example` to `DotWatcher/Config/Secrets.xcconfig` (gitignored).
2. Replace the placeholder with the real key.

`Config/DotWatcher.xcconfig` (the target's base configuration) includes `Secrets.xcconfig` if it exists and passes `LINZ_API_KEY` to the app through `LINZAPIKey` in `Info.plist`. Without the file the app still builds, but the map is blank and the console logs a warning. The key ships inside the app, like the web client's browser key, so treat it as public.

LINZ's licence (CC BY 4.0) requires visible attribution, so each map shows a small "© LINZ CC BY 4.0 · Basemaps data attribution" line at the bottom (`LinzAttribution`). Rotation and tilt are off: the runner pins draw their heading chevrons in screen space, so they only point the right way on a north-up map.

---

## Sign in with Apple and Google

The buttons show only when the server lists a provider (`GET /auth/providers`), which it does while the `sso` switch in `/admin` is on and the provider's settings are in place. The code is in `SsoSignIn.swift`; the plan is `.ai/plans/sso-sign-in.md`.

- **Apple** needs *Sign in with Apple* turned on for the App ID `io.skelstar.DotWatcher` in the Apple developer account. The entitlement is in `DotWatcher.entitlements`.
- **Google** needs an iOS OAuth client for the same bundle ID. Put its client ID in `GOOGLE_IOS_CLIENT_ID` in `Config/DotWatcher.xcconfig` and in the server's `Auth__Google__ClientIds`. Without it the Google button stays hidden. It uses the system's web sign-in sheet, so there's no Google package and no URL scheme to register.

---

## Session flow

After signing in, the main screen leads with joining a session, since most users arrive with an invite code from someone else:

1. **Join via invite code** — `POST /session-invites/{inviteCode}/join`. Joining via the iOS app requests `runner` role; joining via the web client creates `viewer` membership.
2. **Create** — a small "Have your own session? Create one" link opens a sheet that calls `POST /sessions`, making the user the session owner. Share the generated invite code or link with other runners.

The session row (once in a session) is swipeable:
- **Swipe right** — reveals share buttons: SMS, Email, WhatsApp, Map. Each sends or opens the invite link.
- **Swipe left** — reveals a red Leave button. Owners leave without deleting the session; the session persists for other members.

### Invite links (universal links)

The share message carries two links built by `InviteLink` (`InviteLink.swift`):

- `{webBaseURL}/join/{CODE}` — claimed by the app. Tapping it in WhatsApp, Messages etc. on an iPhone with the app opens it; `.onOpenURL` in `ContentView` prefills the invite code boxes (or, if the user is already in a session, asks them to confirm joining). The link never joins on its own. Without the app, it opens a web page with the code and an App Store link.
- `{webBaseURL}/code/{CODE}` — the web viewer, deliberately **not** claimed by the app, for people who only want to watch.

This depends on three things lining up: the `applinks:` entries in `DotWatcher.entitlements` (prod and staging web hosts), Associated Domains enabled on the App ID in the Apple Developer portal, and `client/public/.well-known/apple-app-site-association` being served as JSON from each host with no redirect. Universal links only work on a real device with a signed build.

---

## Auth and session contract

- The app signs in or creates an account with `POST /auth/login` or `POST /auth/register`.
- User access tokens should be stored in Keychain, not `UserDefaults`.
- Sign-out should call `POST /auth/logout` and remove the token from Keychain.
- Account deletion should call `DELETE /me`, stop tracking, clear local account state, and remove the token from Keychain.
- After sign-in, load `GET /me/sessions` to show the user's current memberships.
- The app can post locations only when the selected membership role is `runner`. A session's owner has no special write access beyond that — their own membership just happens to be created with role `runner` too.
- `POST /location` must send `Authorization: Bearer <user access token>`. The server stores the authenticated member display name and ignores any client-supplied runner name.
- `GET /locations/{sessionCode}` returns `403` for valid-looking session codes where the signed-in user is not a member.
- Every request also sends `X-Api-Version: <int>` (the `apiVersion` constant in `LocationManager.swift`), bumped only when this client adopts a change that could break against the server — not on every release. If the server rejects a request with `426` (client below its configured floor), `LocationManager.updateRequired` flips to `true` and `ContentView` presents a blocking "Update Required" screen (`UpdateRequiredView.swift`) — there's no in-app fix, only installing a newer build via TestFlight.

---

## Verification boundary

GitHub Actions does not build or test the iOS project on pull requests; it only builds it when you run the TestFlight upload. iOS verification is manual because it depends on local Xcode, signing, simulator/device availability, Keychain behavior, background-location permissions, and real GPS/background execution.

Manual pre-release checks should cover sign-in/register, Keychain persistence, logout revocation, create session, join via invite, owner/runner-only posting, `401`/`403` handling, the `426` update-required screen, background location, clock-aligned posting, offline retry, and TestFlight packaging.

The app links to:

- Privacy Policy: `https://dot-watcher.skelstar.io/privacy`
- Terms of Use: `https://dot-watcher.skelstar.io/terms`

These pages are beta-oriented drafts and should be reviewed before public App Store release.

---

## Position recording strategy

Phones must not record on a simple repeating timer from app launch — if Runner A starts tracking at `17:46:03` and Runner B at `17:46:47`, their positions are always ~44 seconds apart even though they share the same interval.

**Use clock-aligned intervals instead.** On each tick, snap to the next wall-clock boundary:

```swift
let now = Date().timeIntervalSince1970
let delay = ((floor(now / interval) + 1) * interval) - now
try? await Task.sleep(for: .seconds(delay))
```

This means all phones independently fire at `17:47:00`, `17:47:03`, etc. iOS NTP sync keeps clocks within ~50–200 ms of each other — at jogging pace that's under 60 cm of position error, well within GPS accuracy.

**The `timestamp` in the POST payload is the GPS capture time, not the send time.** Record it when `CLLocation` is read, before the network request. This way retried or delayed POSTs still carry the correct position, and the viewer always shows a coherent snapshot of where everyone was at the same moment.

---

## Location manager configuration

```swift
clManager.desiredAccuracy = kCLLocationAccuracyNearestTenMeters
clManager.distanceFilter = 10.0          // no new fix if stationary
clManager.activityType = .fitness
clManager.pausesLocationUpdatesAutomatically = false  // critical for ultras
clManager.allowsBackgroundLocationUpdates = true
clManager.showsBackgroundLocationIndicator = true     // blue bar — required by Apple
```

**Why these settings:**

- **`NearestTenMeters`** — sufficient accuracy for a dot on a map; the GPS chip works less hard than `kCLLocationAccuracyBest`, saving battery over a multi-hour run.
- **`distanceFilter = 10.0`** — suppresses redundant fixes when the runner is standing still (aid station, toilet stop). The clock-aligned POST still fires on schedule; it just re-uses the last known position.
- **`activityType = .fitness`** — tells iOS this is a workout, preventing aggressive power-saving suspension of location updates.
- **`pausesLocationUpdatesAutomatically = false`** — iOS will otherwise silently stop updates during slow movement. Essential for ultra events where a runner may walk for long stretches.
- **`allowsBackgroundLocationUpdates = true`** — keeps the app posting when the screen is off. Requires `UIBackgroundModes: location` in `Info.plist`.
- **`showsBackgroundLocationIndicator = true`** — displays the blue status bar pill while background location is active. Required by Apple when using background location.

---

## Required Info.plist keys

```xml
<key>UIBackgroundModes</key>
<array>
    <string>location</string>
</array>
<key>NSLocationWhenInUseUsageDescription</key>
<string>DotWatcher uses your location to track your position during a run.</string>
<key>NSLocationAlwaysAndWhenInUseUsageDescription</key>
<string>DotWatcher uses your location in the background to track your position during a run.</string>
<key>NSAppTransportSecurity</key>
<dict>
    <key>NSExceptionDomains</key>
    <dict>
        <key>jakkuu.local</key>
        <dict>
            <key>NSExceptionAllowsInsecureHTTPLoads</key>
            <true/>
        </dict>
    </dict>
</dict>
<key>LSApplicationQueriesSchemes</key>
<array>
    <string>whatsapp</string>
</array>
```

The `NSAppTransportSecurity` exception allows plain HTTP to `jakkuu.local` for Device builds. The `LSApplicationQueriesSchemes` entry allows `UIApplication.canOpenURL` to check whether WhatsApp is installed before showing the WhatsApp share button.

The app requests "Always" authorisation so location continues when the screen locks mid-run.

## Crew

A crew is the people you have chosen: mutual, and tied to your account. The only way to add someone is a one-time
**crew code** they send you (see `.ai/plans/crew-management.md` and `server/README.md`, "Crew").

- `CrewStore.swift` holds the state and calls (through `LocationManager.send`, so the same headers, token and 426 gate);
  `CrewViews.swift` holds the row, the sheet, the add and "your code" screens and the confirmation;
  `CrewLink.swift` parses codes and links and builds the share message; `CrewFormat.swift` has the wording.
- The "Your crew" row sits on the no-session start screen only and draws nothing until `GET /me/crew` succeeds, so a
  build pointed at a server without crew looks as before. The sheet is presented once at the top of `ContentView`
  (`CrewHost`), so a crew link can open it from any screen.
- Codes are shared through `ShareLink`, like invite codes: a message holding `WEB_BASE_URL/crew/{CODE}` and the plain
  code. The QR on the "your code" screen encodes the same link (CoreImage, no dependency). **There is no in-app
  scanner and no camera permission**: people scan with the camera app, which opens the link.
- `.onOpenURL` handles `/crew/{CODE}` (a link opened while signed out is kept until sign-in). The link reaches the app
  because `/crew/*` is in `client/public/.well-known/apple-app-site-association` next to `/join/*`. No entitlement change
  is needed: the associated domains are the same. **Builds without this code ignore the link** (the app opens and does
  nothing), so it only fully works once a build with crew is on the App Store. Without the app, the web fallback page
  shows the code to copy, and typed or pasted codes work regardless.
- A link, a pasted code and a typed code all end at one "Add X to your crew? They'll see you too." confirmation. Nobody is
  added until Add is tapped.
- Crew members are shown by an optional nickname (Settings > Crew, or when first showing your code), falling back to
  their initials. The server never sends usernames.
- No unit tests yet: the Xcode project has no test target (same as `InviteLink`). The Kotlin twins of `CrewLink` and
  `CrewFormat` are tested in `android/app/src/test/.../crew/`.
