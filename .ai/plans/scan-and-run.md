# Scan and Run: join a race without an account

*DotWatcher plan, 3 December 2026. Status: not started.*

**Goal:** a runner who has never seen the app scans a race's QR code, types a bib number and taps Join. There is no
email or password, and the main screen shows only their race.

Tick boxes as work lands. Build and test checks are left to CI (`AGENTS.md`). CI doesn't compile iOS on push, so run
the iOS preview workflow by hand.

## What the runner does

1. **Scan** the QR code on the race poster or in the organiser's email.
2. **Get the app** from the web page that opens. If the app is installed, it opens straight away.
3. **Check the race.** The app shows its name and organiser.
4. **Enter a bib number**, and a name if they like. Tap **Join race**.
5. **Tap Start** when ready. The app explains why it needs location, then the phone asks.
6. **Run.** The screen shows the map and Stop.

A small "Full app" link is always there. "I have an account" is on the Join screen.

## Proposed choices

| Question | Choice |
|---|---|
| How is a runner identified? | Bib number, plus an optional name |
| Is there an account? | Yes, a hidden guest account made when they tap Join |
| How does the app find the race? | QR code first, typed code as backup |
| Does joining start tracking? | No. The runner taps Start |
| What if they already have an account? | They join with it. No guest account is made |
| Does this change the app for others? | No. The simple screen is only for guests |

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
| Names on dots | Most places use two letters | Room for bib numbers |
| Race names | 4-8 characters, unless it is a nearby session (up to 30) | Longer race names |

## The work

### 1. Server: guest accounts

- [ ] Add `POST /auth/guest`. It takes a race code, bib and optional name.
- [ ] In one step, check the race is open, make the account, join as a runner and return a token and the race.
- [ ] Make repeat taps safe: the phone sends a random request ID, so a retry can't make a second account.
- [ ] Add a guest marker to users. Guests have no password and can't use `/auth/login`.
- [ ] Give each guest a random username. Never use the bib or name in it.
- [ ] Limit new guests by network address and by race. Set this high enough for 200 people on one Wi-Fi network.
- [ ] Add a `guest-join` switch, off at first. Switching it off stops new guests but not current runners.
- [ ] Stop guests creating sessions or using crew. Check this on the server, not only in the app.
- [ ] Keep guests off the public casual map. Today, session positions can be copied there
      (`LocationsController.cs`).
- [ ] Add whether the race has ended to the public race details.
- [ ] Allow longer names for races.
- [ ] Tests: ended race, wrong code, retry, limits, login refused, casual copy refused, account deletion.

### 2. Server: bibs

- [ ] Store the bib with the race membership, separate from the name.
- [ ] Refuse a bib already used in that race, with a clear message.
- [ ] Let the organiser free a bib, so a runner with a new phone can join again.
- [ ] Send the bib as an extra field. Older apps ignore it.

### 3. iPhone and Android: the simple screens

- [ ] First launch without a code: Scan, Enter code, or I have an account.
- [ ] Race screen: race name, organiser, bib, name, who can see you, Join race.
- [ ] Ready screen: race name, bib, Start.
- [ ] Explain location before asking. If it's refused, show how to fix it.
- [ ] If there is no signal, keep the code and what they typed, and offer Try again.
- [ ] If the race has ended, say so and offer Enter another code.
- [ ] After the race, offer "Keep using DotWatcher?" and Delete my data.
- [ ] Show bibs of up to four digits on the dots and in the runner list.

### 4. Links, scanning and poster

- [ ] iPhone: open the race screen from a link while signed out.
- [ ] Android: claim `/join/` links.
- [ ] Android: pass the code through the Play Store on a new install.
- [ ] iPhone: scan inside the app after a new install, as the App Store can't pass the code through.
- [ ] Web `/join` page: show the race name, and the right store button for each phone.
- [ ] Admin page: printable poster with the QR code, short code and race name.

### 5. Keep the account

- [ ] Let a guest add an email and password. Keep the same account ID so the run stays theirs.
- [ ] Delete unused guest accounts after a set time (question 3). Decide what happens to their runs first.

## Order

1. **Server guest accounts and bibs** (1 and 2), behind the switch.
2. **Simple screens** on both phones (3), using a typed code.
3. **Links, scanning and poster** (4).
4. **Try it at a small race** before turning it on for everyone.
5. **Keep the account** (5).

Steps 1 and 2 are the smallest useful version.

## Risks

| Risk | What happens | Answer |
|---|---|---|
| App deleted or phone lost | The guest can't sign back in | Organiser frees the bib, runner joins again |
| Location set to "while using" | Tracking may stop when the phone is locked | Explain it, then test on real phones |
| Poor signal at the start | Runner can't join | Send the link the day before |
| Race code shared publicly | Strangers can join or watch | Organiser can remove people. See question 2 |
| Wrong bib typed | A runner takes someone else's bib | Organiser can free it |
| Live token setting is short | Guests stop sending positions mid-race | Check it before launch |

## Done when

- On a new phone, with the app installed, someone can go from scan to joined in under 30 seconds.
- No email or password is asked for.
- A guest is tracked for a full hour with the phone locked, on iPhone and Android.
- A guest never appears on the public casual map.
- Existing accounts and older app versions work as before.
- A guest can delete their account and data.

## Questions for Sean

1. **Bib or name?** Suggested: bib required, name optional. The catch is that fun runs without bibs need another way.
2. **Who can watch?** Today anyone with the code can join, watch and replay. Suggested: give races a separate
   watch-only code. If not, the poster lets anyone who sees it follow every runner.
3. **How long do guest accounts last?** Suggested: 30 days after the race ends.
4. **Who can make a race?** Suggested: admins only for the first trial.
