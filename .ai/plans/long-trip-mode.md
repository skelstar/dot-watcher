# Long trip mode

Status: iPhone built on branch `long-trip-mode`, 31 December 2026. Not yet measured on a phone.

## Why

Someone tracking for 20 hours, or a friend on a road bike trip, needs the battery to last. An earlier 4-hour run used
18%, about 90% over 20 hours.

`critical-battery-pause.md` rejected slower posting because one small POST is cheap. That missed the radio's tail: on LTE
it stays powered after each send (about 11.6 s on the US network measured in Huang et al., MobiSys 2012), so a post every
15 s keeps it awake most of the time. At 5 minutes it's awake about 4% of the time. Newer phones and other networks differ.

## What it does

- **Updates: Normal (15 s) or Long trip (5 min)**, chosen in "Before you go" and in a session's "Share your location?".
  Normal every time, so a short run never gets the slow pace by accident.
- On satellite the slower of the two paces applies (90 s or 5 min).
- **Retries:** a failed post is tried again after 30 s, then 60 s, then 120 s, on any network. Signal coming back posts
  at once only if a post is owed.
- **GPS:** a 50 m distance filter, as at low battery.
- **Auto-stop** still happens on time, not at the next post.
- **iOS no longer pauses GPS at a standstill**, at either pace. Apple leaves restarting it to the app, which can't while
  suspended, so a long café stop could end tracking. The cost is GPS staying on through stops.
- **Maps:** the iPhone maps allow for each person's own pace (`nextExpectedAt`) before showing them as disconnected.
  The web session page counts a session as live for 10 minutes after the last position, not 5.

## Not done

- Android: no Long trip mode. Its maps allow for a slower pace like the iPhone's; older versions of either app don't.
- A smoother trail: collect points between posts and send them together. Needs a server change.
- Switching pace during a run, or automatically at low battery.
- Lower GPS accuracy on a long trip: test in the hills first.

## To investigate later: the open map

With the app open, the Go map loads `GET /casual/live` every 10 s and a session's map loads every 15 s, on Long trip too, so
the radio rarely rests while someone is looking at the map. Left alone for now.

- Measure first: how much an open map costs beyond the screen itself, and how long people keep it open on a long trip.
- Option: load once a minute while this phone is sharing on Long trip, and straight away when the app is opened. The cost
  is that other people's dots move less often.

## To check on a phone

- Phone locked, 30+ minutes on Long trip: posts land every 5 minutes.
- Phone locked with the map left open: `GET /casual/live` stops until the app is opened again. Up to 1.7.7 it
  probably kept going every 10 s: the loop's `scenePhase` check could stay at the value it started with.
- Stand still for 30+ minutes, then move without opening the app: the dot moves again.
- Battery use at each pace: see the battery test below.

## Battery test

Not run yet. How much less battery does Long trip use than Normal, and is it enough for 20 hours?

Same iPhone, 4 hours each, all in the same week:

| Run | Start time | Start % | End % | % per hour |
|---|---|---|---|---|
| Long trip (5 min) | | | | |
| Normal (15 s) | | | | |
| App closed, not sharing (optional) | | | | |

The third run is what the phone uses anyway. Take it off the other two to get the cost of sharing itself.

Keep the same for every run:

- Wi-Fi off, on mobile data. The saving is the mobile radio resting, so Wi-Fi would hide it.
- Phone locked and the app left alone; watch from another device. An open map loads every 10 s at either pace.
- Start at about 90%, unplugged: 100% can stick for a while before it drops.
- Same route or activity, similar signal and temperature, Low Power Mode off.

Start with the phone on a windowsill for each pace, which is easy to repeat. Then do one real outing at each pace, as GPS
may use more when moving.

Reading the result:

- Use the percentage in the status bar. Each position also records the level, but recent iPhones are thought to give apps
  only 5% steps (not checked; a recording will show it).
- 1-2% either way is noise. If the runs are that close, repeat them or run for 8 hours.
- Check in the run's recording that positions arrived at the right pace. Recordings are deleted after 7 days.
- Target: 20 hours from 90% needs under 4.5% an hour, or 18% in 4 hours. The earlier Normal run was right on that.
- Don't expect 20 times better for sending 20 times less often: GPS stays on at both paces.
