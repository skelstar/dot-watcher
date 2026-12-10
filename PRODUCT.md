# Product

<!-- impeccable:product-schema 1 -->

## Platform

adaptive

The iPhone app (SwiftUI, `ios/`) and the Android app (Jetpack Compose, `android/`) are one product. Each follows its
own platform's conventions; the two should be at the same point feature for feature. The web client (`client/`: the
watcher map, landing page, admin panel) is a companion to the apps, not a design lead.

## Users

Today: mostly the owner and a small tester group (TestFlight and Play internal testing). Design choices are still
driven by the owner's own outings and testers' feedback; there are almost no public users yet.

The people the product is built for (from the App Store listing and help, not yet confirmed by real use):

- Someone going out to run, walk, ride or tramp, alone or with others, who wants their crew to see where they are.
- An organiser of a group outing or event (a rogaine, a race), who creates a group and decides who sees who.
- Family and friends at home, watching a shared link on a web map with no app or account.

Undecided: which of these leads once the app is public.

## Product Purpose

DotWatcher shares your live location while you're out, only with the people you choose: your crew, the groups you
join, and anyone you send a link to. Success is that people feel safe being seen by the right people, and never by
anyone they didn't choose.

## Positioning

Who sees you is a rule you can read, not a setting you hope is right. Crew see you by name; a group's organiser picks
its rule (Everyone, No names, Organiser only) and can only make it stricter; strangers nearby see at most a grey dot
with no name, and only if you turned that on; sharing always stops on its own. Joining a group never starts
tracking: nobody sees you until you press Go.

## Operating Context

- Phones used outdoors, at a start line or a meeting point, then locked in a pocket while tracking.
- Go and Stop are holds, not taps, so a pocket can't start or stop sharing.
- Groups are found nearby (a join area on the map, optionally with an entry code) or joined with an invite code.
- Watchers use the web map from a shared link or a group's invite code.
- Validation runs in GitHub Actions CI; the owner has no Mac at work, so iOS screenshots come from the iOS preview
  workflow's demo scenes.

## Capabilities and Constraints

- Go (casual tracking): hold Go, check "Before you go" (who can see me, share for 2-24 h), then tracking; hold Stop.
- Crew: add by code, QR code, or standing together ("Find new crew"); crew alerts when someone in your crew goes out.
- Groups: create (name, length 3 h to 10 days, nearby joining, entry code, who sees who, join notification), join
  nearby or by invite code, leave any time; one group per organiser at a time.
- "Who can see me": crew on/off, people nearby on/off, hide my start area.
- Block or report anyone from the map; delete account from Account.
- Web watch links, GPX routes, satellite tracking on supported iPhones, battery level for watchers.
- Start screen: a grid of tiles the person can rearrange; palette and some flags come from the server.
- The server enforces visibility; the apps only explain it.
- Terminology: say tracking, group, event. Not "run" or "out" in user-facing text ("out" sounds like being excluded).
  Older text still has both; sweeping it is planned work, done carefully.

## Brand Commitments

- Name: DotWatcher.
- Voice: short, plain sentences that say exactly what happens and who sees what. No hype.
- The start screen's look of signs and tiles, in Space Mono (signs) and Red Hat Text (app-wide), with the palette set
  from the server. Treat it as fixed.

## Evidence on Hand

- App Store listing drafts: `.ai/plans/app-store-1.5.0-listing.md`; help text: `ios/DotWatcher/DotWatcher/Help.md`,
  `android/app/src/main/res/raw/help.md`.
- Mock-ups: `.ai/mockups/` (group rules, group sheet tidy, create group sheet, tile library).
- Store assets: `play-store-assets/`, `media-files/`.
- No testimonials, usage numbers or press. Don't invent any.

## Product Principles

1. Privacy first: nobody sees you unless you chose it, and the app always says who can.
2. Nothing starts by surprise: joining, opening or tapping never begins tracking; only Go does.
3. Plain words over clever ones: every line says what happens, to whom, and until when.
4. Calm screens: one clear action per screen, details one tap away.
5. iPhone and Android stay level: a feature isn't done until both have it.
