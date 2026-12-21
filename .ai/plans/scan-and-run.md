# Scan and Run: join a race without an account

*DotWatcher plan, 3 December 2026, revised 14 and 15 December (one join for everyone, race numbers and their tags,
initials or number, the mock-up review).
Status (16 December): all seven steps are built and merged into `staging` (the PRs below). Not yet released to
`main`, and not yet tried on a phone. Next: release and deploy the server, TestFlight and Play builds, try it on
phones (the tag spacing especially), then a small race. Keep the `guest-join` switch off for anyone but testers until
then.*

| Step | What | Branch | PR |
|---|---|---|---|
| 1 | Server: guest accounts | `scan-and-run-server` | #543 |
| 2 | Server: race numbers | `scan-and-run-numbers` | #544 |
| 3 | Server and web: races and the watch code | `scan-and-run-codes` | #545 |
| 4a | iPhone: join by number | `scan-and-run-iphone-join` | #547 |
| 4b | Android: join by number | `scan-and-run-android-join` | #548 |
| 4c | iPhone: guest join | `scan-and-run-iphone-guest` | #549 |
| 4d | iPhone: guest start screen | `scan-and-run-guest-start` | #550 |
| 4e | iPhone: "Before you go" lines | `scan-and-run-before-go` | #552 |
| 4f | iPhone: guest Go map | `scan-and-run-guest-map` | #553 |
| 4g | Android: guest join | `scan-and-run-android-guest` | #554 |
| 4h | Android: guest start screen | `scan-and-run-android-guest-start` | #555 |
| 4i | Android: "Before you go" lines | `scan-and-run-android-before-go` | #556 |
| 4j | Android: guest Go map | `scan-and-run-android-guest-map` | #557 |
| 4k | Server and iPhone: race-number tags | `scan-and-run-map-tags` | #558 |
| 4l | iPhone: grouping close tags | `scan-and-run-tag-groups` | #559 |
| 4m | Android: race-number tags | `scan-and-run-android-tags` | #560 |
| 4n | Web: race-number tags, and a group's watch feed from Go | `scan-and-run-web-tags` | #561 |
| 4o | Both phones, web and server: the rest of step 4 | `scan-and-run-step4-rest` | #563 |
| 5 | Links, the web join page and the poster | `scan-and-run-links` | #564 |
| 7 | Web: the organiser's screen | `scan-and-run-organiser` | #565 |
| 6 | Keep or delete the guest account | `scan-and-run-guest-accounts` | #566 |
| | Simulator: create and join races (on step 3) | `simulator-races` | #551 |

None of the phone work has been tried on a phone yet; the tag spacing especially may need adjusting.

**Goal:** someone who has never seen the app scans a race's QR code, types their race number (a bib, say) and taps
Join. There is no email or password, and the map shows only their race. Signed-in entrants join the same way.

Tick boxes as work lands. Build and test checks are left to CI (`AGENTS.md`). CI doesn't compile iOS on push, so run
the iOS preview workflow by hand.

## Why use it

Main message: **Let your family follow your race. No account needed.**

| Who | What they get |
|---|---|
| Family and friends | See where their runner is, live |
| Organisers | See when each runner was last heard from |
| Runners | Share one link, see other runners, watch the replay |

Family following works with one runner. The organiser's view only helps if most runners join.
This can't be a race's only safety system: phones lose signal and run out of battery.

Mock-ups: https://claude.ai/artifact/28DP9jWDR3E4ZUwMCDNwa2 (private to Sean).

## What the runner does

1. **Scan** the QR code on the race poster or in the organiser's email.
2. **Get the app** from the web page that opens. If the app is installed, it opens straight away. After a new
   install they tap **Paste** in the app, or **Open in the app** back on the web page: no second scan.
3. **Check the race.** The join sheet shows its name, its organiser and who will see them.
4. **Enter their race number**, and a name if they like. Tap **Join**, or **Join and Go now** at the start line.
5. **Share with family**, if they like, with the share button. This can be done before Go or while tracking.
6. **Press Go** when ready. The app explains why it needs location, then the phone asks.
7. **Race.** The Go map shows their race, a share button and Stop.

Someone who is signed in does steps 3 to 7 the same way. "I have an account" is on the join sheet for guests.

## Decisions

The race number (then called the bib), watch code, guest lifetime and race creation choices were agreed by Sean on
3 December 2026.

| Question | Choice |
|---|---|
| How is a runner identified? | Race number (required), plus an optional name. See "Race numbers" |
| Is there an account? | Yes, a hidden guest account made when they tap Join |
| How does the app find the race? | QR code first (with the phone's Camera app), typed code as backup |
| Who can watch? | Anyone with the race's watch code, which is separate from its join code |
| How long do guest accounts last? | 30 days after the race ends |
| Who can make a race? | Admins only, for the first trial |
| Does joining start tracking? | No. The runner presses Go. "Join and Go now" does both, as for groups today |
| What if they already have an account? | They join with it. No guest account is made |
| Is there a separate guest app? | No (changed 14 December). See "One join for everyone" |
| How does a new iPhone install get the code? | Copied on the web page, then Paste or "Open in the app" (15 December) |

### One join for everyone

Sean chose this on 14 December 2026, replacing the guest-only "simple screens".

Joining a race is the same whether you are signed in or not, and it is today's join sheet (`NearbyJoinSheet`):

1. Give the label the group asks for: its number, or initials (see "Initials or number").
2. Read who will see you, from the group's rule (`group-rules.md`).
3. Tap **Join** (or **Join and Go now**). Press **Go** when ready.

A guest still gets a hidden guest account when they tap Join, so "not signed in" means "guest" on the server. Inside
the race, the group's rule decides who sees whom, for guests and signed-in runners alike. Being signed in only adds
what is outside the race:

| | Guest | Signed in |
|---|---|---|
| The race's dots | By the race's rule | By the race's rule |
| Crew, other groups, nearby grey dots | Not shown | As today |
| Seen by people outside the race | Never (not on the public map) | As today |

### Initials or number

Sean chose this on 15 December 2026. There is no "race" type of group.

- Every person in a group needs one label on the map. When making a group, the organiser picks **People are shown
  by: Initials or Number**. Initials is the default, as today.
- **Initials:** signed-in people use their account's initials and type nothing. Guests type initials.
- **Number:** everyone types the number they were given, signed in or not, plus an optional name. The account's
  initials aren't shown to the group.
- It can't be changed once the group is made, as people have already joined with one kind of label.
- Crew in the same group still see each other by initials. Everyone else sees the number.
- The app's own words stay general: **Join**, "group". Only the group's name ("Ridge Run 50k") is the
  organiser's.
- In this plan, **a race** means a group shown by number that guests may join. For the first trial only admins
  can make one. Whether guests may join is a separate switch from the label choice.
- Mock-ups: "New group: initials or number" in the "One join for everyone" row.

### Race numbers

Sean chose this on 14 December 2026, so races aren't only for runners.

- A race number is whatever the race uses to tell entrants apart: a bib number in a running race, a sail
  number in a yacht race ("NZL32"), a car number in a rally.
- The app calls it just **Number** ("Your number", "Number 214"), with no step to name it, so making a group
  stays quick (Sean, 15 December). Letting organisers name it ("Bib number", "Sail number") can come later.
- It takes letters and numbers. The length limit is still to settle (about 6 characters).
- The plan says "race number" for the idea. Bib is the running example.
- The mock-ups say "number". "Join, a yacht race (guest)" shows one with letters (NZL32).

### Race numbers on the map

Sean chose this on 14 December 2026. It is drawn in the mock-ups' "Race-number tags on the map" row.

Today every dot label is cut to two characters, so 1234, 1299 and 12345 would all show "12". Race numbers
don't go inside the dot. Instead:

- The dot is small, about 14 pt across (today's is 33 pt on iPhone, 35 dp on Android).
- The race number goes in a tag that runs up and to the right at 45°. The number is tilted with it.
- The end of the tag nearest the dot is a square point (a 90° corner) aimed at the dot.
- Every race number uses a tag, even one or two characters long, so the map looks the same throughout.
- When runners are close, their tags group together, flush along their long edges, in the same left-to-right
  order as the dots. The group moves a little away from the dots, and a thin line joins each tag to its dot.
- The race number never gets cut short.

## What exists today

| Piece | Today | What's missing |
|---|---|---|
| Sign-up | Needs email, password and initials | Guest accounts |
| Login token | Lasts a year in `appsettings.json` | Nothing, if the live setting matches |
| Race details | Name and organiser can be read without login | Whether the race has ended |
| Joining by code | Works, but needs login | Works for guests once they have a token |
| iPhone links | `/join/CODE` is set up, but waits for sign-in | Open the race screen instead |
| Android links | Only `/crew/` links open the app | Add `/join/` |
| QR codes | Both apps can draw them | Reading them inside the app |
| Names on dots | Every label is cut to two characters | Race-number tags (see "Race numbers on the map") |
| Watching | The join code also lets anyone watch and replay | A separate watch-only code |
| Race names | 4-8 characters, unless it is a nearby session (up to 30) | Longer race names |

## The work

### 1. Server: guest accounts

- [x] Add `POST /auth/guest`. It takes the group's code, initials and a request ID. The race number (and optional
      name) comes with step 2; until then guests join initials groups only.
- [x] In one step, check the race is open, make the account, join as a runner and return a token and the race.
- [x] Make repeat taps safe: the phone sends a random request ID, so a retry can't make a second account.
- [x] Add a guest marker to users. Guests have no password and can't use `/auth/login`. `/me` and sign-in replies
      say `isGuest: true` for a guest only.
- [x] Give each guest a random username. Never use the race number or name in it.
- [x] Limit new guests by network address (600 an hour) and by race (1000 an hour). Behind the proxy every phone can
      look like one address, so the address limit is well above 200 people on one Wi-Fi network. Retries don't count.
- [x] Add a `guest-join` switch, off at first. Switching it off stops new guests but not current runners. It's on the
      admin page's Users tab, with the other switches.
- [x] Stop guests creating sessions or using crew. Check this on the server, not only in the app.
- [x] Keep guests off the public casual map. Today, session positions can be copied there
      (`LocationsController.cs`). A guest can't turn on "seen by people nearby", and the casual read ignores it for
      guests anyway.
- [x] Show guests only their race: no crew, other groups or nearby grey dots in what they fetch, and never show a
      guest to anyone outside the race. They can't join groups that need an account, or nearby ones, and don't get
      other groups' join areas or "group near you" alerts.
- [x] Races use the group rules (`group-rules.md`). The admin picks one when making the race. (Already so.)
- [x] Add whether the race has ended to the public race details. (`ended` was already there; `allowGuests` is new.)
- [x] Allow longer names for races. (Any group name is already 1-30 characters.)
- [x] Tests: ended race, wrong code, retry, limits, login refused, casual copy refused, account deletion
      (`GuestJoinTests.cs`).

### 2. Server: race numbers

- [x] Store how the group shows people (initials or number) with the group, set when it is made. Refuse changes
      afterwards. (`shownBy` on `POST /sessions`; nothing can change it later.)
- [x] Number groups: show each member by number, except to their crew, who still get initials. The organiser keeps
      their initials and needs no number.
- [x] Store the race number with the race membership, separate from the name. Joins (by code, nearby, or as a guest)
      take `raceNumber` and an optional `name` (up to 40 characters). A member rejoining without one keeps theirs.
- [x] Refuse a race number already used in that race, with a clear message (409, `reason: number_taken`). A join
      without one is refused with `reason: number_required`, which also tells an older app to update.
- [x] Let the organiser free a race number, so a runner with a new phone can join again
      (`DELETE /sessions/{id}/numbers/{number}`: whoever holds it leaves the group).
- [x] Accept letters and numbers. Compare them ignoring case and spaces, so "nzl 32" is NZL32. Up to 6 characters for
      now (`RaceNumber.MaxLength`), as the limit is still open.
- [x] Send the race number and how the group shows people as extra fields. Older apps ignore them.
      (`shownBy` and `raceNumber` on memberships; `shownBy`, and members' numbers and names, on the admin page's API.)

### 3. Server and web: races and the watch code

- [x] Let an admin create a race. Other accounts can't during the first trial; check this on the server.
      (`POST /admin/groups`, and "New race" in the admin page's Groups tab. Only an admin can let guests in, so no
      one else can make a race.)
- [x] Mark groups that guests may join (admin-only for the trial), so these rules leave other groups as they are.
      Done with step 1: `allow_guests` on the group, set in the admin page's Groups tab.
- [x] Give each race a join code and a separate watch code. (`watch_code`, 8 letters so it can't be taken for a
      6-letter join code. A group gets one when guests are let in, and keeps it if they're shut out again.)
- [x] Join code: shows the race details and lets people join. It can't be used for live positions or replay.
      (403 `reason: join_code`.)
- [x] Watch code: lets people watch and replay. It can't be used to join. (403 `reason: watch_code`, guests too.)
- [x] Check every `/session-invites/{code}` route against these rules, including the recording and route ones.
      (Details: either code, with `canJoin` and `canWatch`. Locations, trail, route and pins: watch code only. The
      admin recording routes: either code.)
- [x] Never send the join code to watchers. Guests may have the watch code, to share with family. (The details
      never carry a code; every member gets `watchCode`.)
- [x] Use the watch code in a race's watch links, in both apps and on the web. (Share messages and Android's
      "Open web map" use `watchCode` when there is one. The watch page showed nobody until 4n built a group's watch
      feed from members' Go positions.)
- [x] Remove the "watch live" link from a race's `/join` page, as it uses the join code. (Shown only when the
      details say `canWatch`.)
- [x] Let an admin replace either code if it leaks. (`POST /admin/groups/{id}/codes/join` or `/codes/watch`, with
      Replace buttons in the Groups tab.)
- [x] Tests: each code is refused for the other's job; ordinary sessions work as before. (`WatchCodeTests.cs`.)

### 4. iPhone and Android: one join sheet, and a guest's view

- [x] First launch without a code: Paste, Enter a code, or "account: I already have one", and a line saying to scan the poster
      again with the Camera app. No in-app scanner (Sean, 15 December), so no camera permission, as in the Crew plan.
      *iPhone, first part: the sign-in screen has "Joining a race? Join with a code", which looks the group up and
      opens the guest join sheet if it takes guests. Android the same. The full first-launch screen (Paste first) is
      still to do.* *Done (4o): the signed-out screen starts with "Joining a group?": Paste (a code, or the
      `/join/` link the web page copies), Enter a code, "Or scan the poster again with your Camera app", then "I already
      have an account". iPhone uses SwiftUI's `PasteButton` (no paste warning), here and on the code sheet; Android
      reads the clipboard only when Paste is tapped. It's a form, not the sign-look screen in the mock-up.*
- [x] New group sheet: "People are shown by: Initials or Number", each with a small picture. Nothing else to
      fill in for Number. *Done on both phones (`ShownByPicker`).*
- [x] Join sheet: when the group shows people by number, ask for the number (and an optional name) in place of
      initials, labelled "Your number". Guests joining an initials group type initials. Keep the rule chip and lines,
      Join and Join and Go now. The same sheet for guests and signed-in runners. *iPhone, signed in: done. Joining by
      code now looks the group up (`GET /session-invites/{code}`, which gained `shownBy`, `visibility` and `endsAt`;
      the nearby list gained `shownBy`) and opens the same join sheet as a nearby group. Android the same, though it has
      no rule chip (Android has no group rules yet). Guests: see the next item.*
- [x] Guests' join sheet also shows the deletion date and "I have an account". *iPhone done: guests type initials
      in an initials group, the sheet joins through `POST /auth/guest` (one request id per sheet, so retries find the
      same account) and signs in with the guest account. The date is 30 days after the group ends; deletion itself is
      step 6 and must be live before guest join is switched on. Android the same (`AuthScreen`, `joinAsGuest`).*
- [x] After joining: the start screen gets the group's sign, labelled "group joined", with the race number and when
      it ends, above Go. *Both phones: "GROUP JOINED" (your own group stays "GROUP"), and the line reads "Kiri's ·
      Number 214 · ends 18:00" (4o).*
- [x] Guests' start screen: their race and Go. Tiles that need an account (crew, new group) are hidden. *iPhone done:
      crew, New group and the nearby tile are hidden (the server refuses guests all three), and the crew store doesn't
      ask. The Account sheet has no username, crew or sign out (a guest can't sign back in); it says when their data
      is deleted and offers "Delete my data now". Android the same (`isHere`, `AccountSheet`, `CrewModel`).*
- [x] Before you go: one line per audience, each ending in a drawing of how they see you. "Everyone in the group
      sees you as" the number tag (or initials dot), and for guests "Nobody outside the group sees you". Signed in, also
      "Your crew sees you as" the initials dot and "People nearby see you as" the grey dot. *iPhone done
      (`WhoSeesYouSummary`): each group's line ends in the number tag or initials dot (a plain dot under No names,
      "Only Mia sees you, as" under Organiser only), with the group's own sentence under it. Guests get no crew line,
      no switches and no "Change who can see me". Android the same, without group rules, which Android doesn't have
      yet: each group's line ends in the number tag or initials dot.*
- [x] Guests' Go map: only their race's dots, when the last position was sent, a share button (the icon alone) and
      Stop. *iPhone done: the server already sends a guest only their race; the rail has just the share button (no
      "Who can see me" or crew), and the bottom chip says "Sent 12 s ago". Android the same (the tracking state now
      keeps `lastSentAt`).*
- [x] Stop is a tap, not a hold, with a "Stop tracking?" confirm (Sean, 15 December). Same for everyone.
      (Already so on both phones (`StopPill`); iPhone's "Before you go" said "Hold the red Stop", now "Tap".)
- [x] The share button sends the watch link, opened on that entrant's race number. Say that it shows the whole race.
      *iPhone: "Share the race" sends `/code/{watchCode}?follow=214` and says it shows the whole race, every runner.
      Android the same. The web page follows that runner once they're on the map (`?follow=`).*
- [x] Before that runner starts, the link says "Not started yet". *Web (4o): "214 hasn't started yet. Their dot shows
      here once they press Go."*
- [x] Explain location before asking. If it's refused, show how to fix it. *iPhone (4o): "Before you go" says what
      to choose before the phone asks, warns at While Using, and when it's off says so with Open Settings and holds Go
      back. Android already had both (`BackgroundLocationRequiredScreen`).*
- [x] If there is no signal, keep the code and what they typed, and offer Try again. *Both phones (4o): the code
      lookup and the join sheet keep everything, and the button reads Try again.*
- [x] If the race has ended, say so and offer Enter another code. *Both phones (4o), also for an unknown code or a
      watch code.*
- [x] After the race, say it has ended and list what an account adds: crew who see you whenever you hold Go, an
      alert when someone in your crew starts tracking (while you're tracking too), your own groups, and other groups
      nearby or by code. Then Make an account and Delete my data now, and the deletion date. *Both phones (4o): a guest
      whose group has ended (the server stops listing it) gets this sheet, with Join another group in place of Make an
      account, which needs step 6's server work first.*
- [x] Show each entrant as a small dot with a race-number tag, as in "Race numbers on the map". Do this on iPhone, Android and the
      web watch page. Ordinary sessions keep today's initials dots. *Server: Go-map positions shown because of a
      number group carry `raceNumber` (crew, who see initials, don't). iPhone done on the Go map (`RaceNumberMapPin`):
      a 14 pt dot on the position, the whole number on a 45° tag with a square point, the own dot too; faded when
      stale. Android done the same (`RaceTags.kt`: one bitmap per tag on its own map layer, placed by its top-left
      corner from the dot). Web done the same (`raceTags.ts`, `RaceTag.tsx`).*
      *Found on the way: a group's watch page showed nobody, since members go out on Go and Go positions are stored for
      Go only. `/session-invites/{code}/locations` now adds each current member's live Go position while the group is
      active, as the group's rule lets an outsider see it (Sean, 15 December): Everyone by name or number; No names,
      dots with no name (`noName`), the organiser by name; Organiser only, nobody. The trail (`/trail`) doesn't
      include Go positions yet.*
- [x] Group the tags of runners who are close together, with a line from each tag to its dot. *iPhone done
      (`RaceTagLayout`): dots within 40 pt on screen share a group; their tags sit flush along their long edges in
      the dots' left-to-right order, 34 pt up and to the right of the group's middle, each with a thin line to its
      dot. Laid out from the map's scale each time it settles (`onScaleChanged`). Android the same, from the map's
      projection each second. Web the same, on each map move and poll.*
- [x] Show the whole race number in the entrant list. *Both phones (4o): the Go map's people chip and list show the
      whole number on the dot. Found on the way: in a number group, members' Go positions carried their account initials
      in `displayName`; the server now sends the number there instead.*

### 5. Links, scanning and poster

- [x] iPhone: open the join sheet from a link while signed out. *(5) The sign-in screen looks the link's code up as if
      typed, and a group that takes guests opens its join sheet; the code stays pending for after signing in otherwise.*
- [x] Android: claim `/join/` links. *(5) Added to the App Link filter (`assetlinks.json` already lists the app);
      signed out it's looked up as on iPhone, signed in it opens the code entry filled in.*
- [x] Android: pass the code through the Play Store on a new install. *(5) The web page's Play Store link sets
      `referrer=code=RIDGE7`; the app reads it once on first launch (Play Install Referrer). Android is still a closed
      beta, so only testers can install from it.*
- [x] iPhone: the App Store can't pass the code to a new install, so (Sean, 15 December):
  - [x] Web page: tapping the App Store button also copies the group's link, and says "Group code copied".
  - [x] Web page: an "Installed? Open in the app" button, a universal link to `/join/CODE`. Safari keeps the page
        open during the install, so this opens the join sheet with the code. *(5) Changed: iOS won't open a universal
        link from a page on the same site, so the button is `dotwatcher://join/CODE`, the app's own scheme (iPhone
        `CFBundleURLTypes`, Android an intent filter). If the app isn't installed, Safari says it can't open it.*
  - [x] First launch: iOS's own Paste button (`UIPasteControl`), which reads the copied link without the paste
        warning. Never read the clipboard without that tap. *(4o) SwiftUI's `PasteButton`, which is the same control.*
  - [x] Typing the code stays as a fallback, and scanning the poster again with the Camera app opens the join sheet
        once the app is installed. Later, an App Clip could join without installing; not for the trial.
- [x] Web `/join` page: show "Let your family follow you", the group's name, and the right store button for each
      phone. *(5) In the sign look: the group's name and organiser on a navy sign, the App Store on iPhone, Google Play
      on Android (both elsewhere), "Installed? Open in the app" on phones, the code to type, and "This group has
      ended" when it has.*
- [x] Admin page: printable poster with the join QR code, join code, race name and the same message. Leave the watch code off.
      A Print poster button on the group's row opens it with a print style, so the browser's Print (or Save as PDF for a
      print shop) gives one A4 page. Later, when organisers who aren't admins can make races, a Poster button in the app
      could share the PDF (Print, AirDrop, email) from the phone's share sheet. *(5) "Print poster" in the group's
      editor. The QR code comes from the server (`GET /admin/groups/{id}/poster-qr`, QRCoder), since the web client
      has no QR library; it holds the group's `/join/` link on the admin page's own web host.*

### 6. Keep or delete the account

- [x] Let a guest add an email and password. Keep the same account ID so the run stays theirs. *(6) `POST /me/account`
      (an email, a password and initials, as Create takes), from "Make an account" in a guest's Account sheet and the
      "has ended" sheet, on both phones.*
- [x] Delete guest accounts and their data 30 days after the race ends. If they joined several races, count from
      the last one. Adding an email and password stops this. *(6) Each guest keeps its deletion date
      (`users.guest_delete_after`, moved later by each group joined), since finished groups are deleted after 7 days;
      the hourly maintenance deletes guests past it as DELETE /me does. A guest with no date (joined before this) goes
      40 days after the account was made.*
- [x] Tell guests the deletion date on the Join screen and after the race. *(4) The join sheet and the "has ended"
      sheet.*

### 7. Organiser screen (web)

- [x] Show it only to admins and the race's owner. Check this on the server. *(7) `GET /sessions/{id}/entrants`
      (the owner; anyone else 404) and `GET /admin/groups/{id}/entrants`. The page is `/organise/{id}`: an admin opens
      it from "Entrants" in the Groups tab, the organiser signs in on the web.*
- [x] List every race number with its state (Not started, Sharing or Stopped) and when it was last seen. *From
      members' Go positions since the group was made: out on Go now is Sharing, back is Stopped.*
- [x] Put runners who are Sharing but not seen for 15 minutes at the top. Say "Not seen", never "Missing".
- [x] Find a race number. Tap it to see its last position on the map.
- [x] Remove an entrant or free a race number. *One button: removing frees the number
      (`DELETE /sessions/{id}/members/{userId}` for the owner).*
- [x] Say that the list only covers people who joined in the app, and that a late update may just mean no signal.
- [x] Work on a phone and a laptop. *Laid out for a phone first, up to 720 px wide. Polls every 30 s.*

## Order

1. **Server: guest accounts, race numbers, races and watch code** (1 to 3), behind the switch.
2. **Race number on the join sheet and the guest's view** on both phones (4), using a typed code.
3. **Links, scanning and poster** (5).
4. **Organiser screen** (7), as the trial needs it.
5. **Try it at a small race** before turning it on for everyone.
6. **Keep or delete the account** (6). Deletion must be live within 30 days of the trial race.

Steps 1 and 2 are the smallest useful version.

## Risks

| Risk | What happens | Answer |
|---|---|---|
| App deleted or phone lost | The guest can't sign back in | Organiser frees the race number, entrant joins again |
| Location set to "while using" | Tracking may stop when the phone is locked | Explain it, then test on real phones |
| Poor signal at the start | Runner can't join | Send the link the day before |
| Join code shared publicly | Strangers can join, but not watch by code | Admin removes them or replaces the code |
| Watch code shared publicly | Strangers can follow every runner | Admin replaces the code |
| Organiser trusts the list too much | A runner in trouble is missed, or a search starts for no reason | Show the warning; keep normal race checks |
| Wrong race number typed | An entrant takes someone else's number | Organiser can free it |
| Live token setting is short | Guests stop sending positions mid-race | Check it before launch |

## Done when

- On a new phone, with the app installed, someone can go from scan to joined in under 30 seconds.
- No email or password is asked for.
- Guests and signed-in runners join a race through the same join sheet.
- An organiser can make a group shown by number, and members outside your crew see your number, not your initials.
- A guest sees only their race on the map, and nobody outside the race sees them.
- A guest is tracked for a full hour with the phone locked, on iPhone and Android.
- A race's join code can't be used to watch, and its watch code can't be used to join.
- A runner can send their family a link that opens on their race number.
- An organiser can see when each race number was last heard from, and other people can't open that screen.
- Only admins can create races.
- Guest accounts are deleted 30 days after their last race ends.
- A guest never appears on the public casual map.
- A five-character race number (12345 or NZL32) shows in full on the map, and entrants close together can still be
  told apart.
- Existing accounts and older app versions work as before.
- A guest can delete their account and data.

## Organisers can let guests in (22 December 2026)

Until now only an admin could mark a group as taking guests (`allow_guests`), so only races took them. An organiser can now do it
for an ordinary group:

- **New group sheet** (iOS and Android): "Let people without an account join", off by default. Sent as `allowGuests` on
  `POST /sessions`.
- **Organiser's group form** (iOS) and group sheet and card (Android): the same switch, read and set with
  `GET/PUT /sessions/{id}/allow-guests` (owner only). Turning it off removes nobody; only joins from now on change.
- **No watch code is made** for these groups: the invite code still joins and watches, as in any group. A race (shown by
  number) keeps its admin-set watch code, and its owner can't change this switch, so the switch isn't shown for one.
- Joining is unchanged: `POST /auth/guest` with the invite code, behind the guest-join feature switch. A guest types
  initials and sees only their group.
