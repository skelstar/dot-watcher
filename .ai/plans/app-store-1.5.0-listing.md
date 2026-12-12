# App Store listing for 1.5.0: drafts

*4 December 2026. Step 6 of `app-store-public-release.md`. Text to paste into App Store Connect, plus what to check there.*

Read from the live store page on 4 Dec: version 1.4.2, age rating 13+, five screenshots, no support URL shown.

## What's New (required)

Submitted as **1.6.0** (12 Dec 2026), not 1.5.0. This covers everything since 1.4.2, the version on the store. Map pins
aren't in it: they're behind the `map-pins` feature, off for the store build.

```
- Groups: start one with any name, share its invite code, and see each other by name while you're out.
- Choose who sees who in your group: everyone by name, no names, or only you as the organiser.
- Join a group near you, or with a six-letter invite code.
- Get a notification in the app when someone joins your group, or when there's a group near you.
- Add crew in person: find people standing next to you, and get an alert when someone in your crew goes out.
- Block or report anyone from the map.
- A new start screen made of tiles, a fresh look, and lots of fixes.
```

## Promotional text (160 of 170 characters)

Promotional text can be changed at any time, without a new version.

```
New: groups. Join a run near you or use an invite code, and everyone in the group sees each other by name while you're out. Block or report anyone from the map.
```

## Description

This replaces the whole description. It removes "only shared with people you invite" (no longer true), "from Settings"
(now Account), the two typos, and the promise of a viewing link for spectators of a group (they now get live dots
only).

```
DotWatcher shares your live location while you're out running, with the people you choose: your crew, the groups you join, and anyone you send a link to.

GO
Hold Go on the start screen and you're out. Your crew sees your dot by name on their map, updated every 15 seconds, even with your phone locked in your pocket. Hold Stop when you're done. Sharing always stops on its own after the time you pick.

GROUPS
Join a group with an invite code, or find runs near you and join on the spot. Everyone in the group sees each other by name while they're out, wherever they are. Joining doesn't start tracking: nobody sees you until you press Go. Leave a group at any time.

Organising an event? Create a group, share the invite code, and let people nearby join from the start line.

YOUR CREW
Add the people you run with: send a code, show a QR code, or find each other when you're standing together. While you're out, get an alert when someone in your crew heads out too.

WATCHING FROM HOME
Send family and friends a link to watch your run on a web map. No app or account needed.

YOU'RE IN CONTROL
- "Who can see me": your crew, people nearby as a dot with no name, or nobody.
- Hide your start area from people nearby.
- Block or report anyone from the map.
- Delete your account and its data from Account.

ALSO
- A topographic map of New Zealand.
- Add a GPX route to your run.
- Satellite: on a supported iPhone and carrier, your dot keeps moving with no cell signal.
- The people watching can see your battery level.

A NOTE ON SAFETY
Location data can be delayed, inaccurate, or unavailable. Don't use DotWatcher for emergency, rescue, medical, or other safety-critical purposes.
```

## Keywords (97 of 100 characters)

Check them against the current keywords in App Store Connect before replacing. Words already in the app name or
category don't need repeating.

```
running,run,trail,race,group,crew,live location,tracking,GPS,map,club,event,spectator,share,watch
```

## Screenshots

Sean takes them on a large iPhone (decision 17). App Store Connect asks for one iPhone size and scales it for the
others; check which size it asks for on the 1.5.0 page.

Suggested five, in order:

1. The start screen with tiles.
2. The Go map with crew and a group member (a faint dot).
3. A group: the group sign or "Your groups".
4. Adding crew: "Find new crew" with someone in the list.
5. "Who can see me".

The iOS preview workflow can make the start screen shot, but its map is blank (no map key), so take the map shots on
a phone.

## App Privacy (check against PR #491)

- [ ] Add **Device ID** and **Product Interaction** (both linked to you, not tracking), to match
      `PrivacyInfo.xcprivacy`.
- [ ] **Email Address**: the live page lists it under "Data Not Linked to You". The 1.4.0 checklist says it was changed
      to linked. Check it and publish if needed.

## Other checks

- [ ] **Support URL**: set to https://dot-watcher.skelstar.io/support. The live page shows none.
- [ ] **Age rating**: live at 13+. Go through the questions again with groups in mind: strangers can now see you by
      name in a group, but there's no chat or messaging.
- [ ] **Privacy policy URL**: https://dot-watcher.skelstar.io/privacy. It must be deployed with PR #491's text before
      submitting.
