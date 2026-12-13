# Scan and Run: join a race without an account

*DotWatcher plan, 3 December 2026. Status: not started.*

**Goal:** a runner who has never seen the app scans a race's QR code, types a bib number and taps Join. There is no
email or password, and the main screen shows only their race.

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
2. **Get the app** from the web page that opens. If the app is installed, it opens straight away.
3. **Check the race.** The app shows its name and organiser.
4. **Enter a bib number**, and a name if they like. Tap **Join race**.
5. **Share with family**, if they like. This can be done before Start or while running.
6. **Tap Start** when ready. The app explains why it needs location, then the phone asks.
7. **Run.** The screen shows the map, Share with family and Stop.

A small "Full app" link is always there. "I have an account" is on the Join screen.

## Decisions

The bib, watch code, guest lifetime and race creation choices were agreed by Sean on 3 December 2026.

| Question | Choice |
|---|---|
| How is a runner identified? | Bib number (required), plus an optional name |
| Is there an account? | Yes, a hidden guest account made when they tap Join |
| How does the app find the race? | QR code first, typed code as backup |
| Who can watch? | Anyone with the race's watch code, which is separate from its join code |
| How long do guest accounts last? | 30 days after the race ends |
| Who can make a race? | Admins only, for the first trial |
| Does joining start tracking? | No. The runner taps Start |
| What if they already have an account? | They join with it. No guest account is made |
| Does this change the app for others? | No. The simple screen is only for guests |

### Bibs on the map

Sean chose this on 14 December 2026. It is drawn in the mock-ups' "Bib tags on the map" row.

Today every dot label is cut to two characters, so bibs 1234, 1299 and 12345 would all show "12". Bibs
don't go inside the dot. Instead:

- The dot is small, about 14 pt across (today's is 33 pt on iPhone, 35 dp on Android).
- The bib goes in a tag that runs up and to the right at 45°. The number is tilted with it.
- The end of the tag nearest the dot is a square point (a 90° corner) aimed at the dot.
- Every bib in a race uses a tag, even one or two digits, so the map looks the same throughout.
- When runners are close, their tags group together, flush along their long edges, in the same left-to-right
  order as the dots. The group moves a little away from the dots, and a thin line joins each tag to its dot.
- The bib never gets cut short.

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
| Names on dots | Every label is cut to two characters | Bib tags (see "Bibs on the map") |
| Watching | The join code also lets anyone watch and replay | A separate watch-only code |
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

### 3. Server and web: races and the watch code

- [ ] Let an admin create a race. Other accounts can't during the first trial; check this on the server.
- [ ] Mark races, so these rules leave ordinary sessions as they are.
- [ ] Give each race a join code and a separate watch code.
- [ ] Join code: shows the race details and lets people join. It can't be used for live positions or replay.
- [ ] Watch code: lets people watch and replay. It can't be used to join.
- [ ] Check every `/session-invites/{code}` route against these rules, including the recording and route ones.
- [ ] Never send the join code to watchers. Guests may have the watch code, to share with family.
- [ ] Use the watch code in a race's watch links, in both apps and on the web.
- [ ] Remove the "watch live" link from a race's `/join` page, as it uses the join code.
- [ ] Let an admin replace either code if it leaks.
- [ ] Tests: each code is refused for the other's job; ordinary sessions work as before.

### 4. iPhone and Android: the simple screens

- [ ] First launch without a code: Scan, Enter code, or I have an account.
- [ ] Race screen: race name, organiser, bib, name, who can see you, Join race.
- [ ] Ready screen: race name, bib, Share with family, Start.
- [ ] Running screen: map, when the last position was sent, Share with family, Stop.
- [ ] Share with family sends the watch link, opened on that runner's bib. Say that it shows the whole race.
- [ ] Before that runner starts, the link says "Not started yet".
- [ ] Explain location before asking. If it's refused, show how to fix it.
- [ ] If there is no signal, keep the code and what they typed, and offer Try again.
- [ ] If the race has ended, say so and offer Enter another code.
- [ ] After the race, offer "Keep using DotWatcher?" and Delete my data.
- [ ] Show each runner as a small dot with a bib tag, as in "Bibs on the map". Do this on iPhone, Android and the
      web watch page. Ordinary sessions keep today's initials dots.
- [ ] Group the tags of runners who are close together, with a line from each tag to its dot.
- [ ] Show the whole bib in the runner list.

### 5. Links, scanning and poster

- [ ] iPhone: open the race screen from a link while signed out.
- [ ] Android: claim `/join/` links.
- [ ] Android: pass the code through the Play Store on a new install.
- [ ] iPhone: scan inside the app after a new install, as the App Store can't pass the code through.
- [ ] Web `/join` page: show "Let your family follow your race", the race name, and the right store button for each phone.
- [ ] Admin page: printable poster with the join QR code, join code, race name and the same message. Leave the watch code off.

### 6. Keep or delete the account

- [ ] Let a guest add an email and password. Keep the same account ID so the run stays theirs.
- [ ] Delete guest accounts and their data 30 days after the race ends. If they joined several races, count from
      the last one. Adding an email and password stops this.
- [ ] Tell guests the deletion date on the Join screen and after the race.

### 7. Organiser screen (web)

- [ ] Show it only to admins and the race's owner. Check this on the server.
- [ ] List every bib with its state (Not started, Sharing or Stopped) and when it was last seen.
- [ ] Put runners who are Sharing but not seen for 15 minutes at the top. Say "Not seen", never "Missing".
- [ ] Find a bib. Tap it to see its last position on the map.
- [ ] Remove a runner or free a bib.
- [ ] Say that the list only covers people who joined in the app, and that a late update may just mean no signal.
- [ ] Work on a phone and a laptop.

## Order

1. **Server: guest accounts, bibs, races and watch code** (1 to 3), behind the switch.
2. **Simple screens** on both phones (4), using a typed code.
3. **Links, scanning and poster** (5).
4. **Organiser screen** (7), as the trial needs it.
5. **Try it at a small race** before turning it on for everyone.
6. **Keep or delete the account** (6). Deletion must be live within 30 days of the trial race.

Steps 1 and 2 are the smallest useful version.

## Risks

| Risk | What happens | Answer |
|---|---|---|
| App deleted or phone lost | The guest can't sign back in | Organiser frees the bib, runner joins again |
| Location set to "while using" | Tracking may stop when the phone is locked | Explain it, then test on real phones |
| Poor signal at the start | Runner can't join | Send the link the day before |
| Join code shared publicly | Strangers can join, but not watch by code | Admin removes them or replaces the code |
| Watch code shared publicly | Strangers can follow every runner | Admin replaces the code |
| Organiser trusts the list too much | A runner in trouble is missed, or a search starts for no reason | Show the warning; keep normal race checks |
| Wrong bib typed | A runner takes someone else's bib | Organiser can free it |
| Live token setting is short | Guests stop sending positions mid-race | Check it before launch |

## Done when

- On a new phone, with the app installed, someone can go from scan to joined in under 30 seconds.
- No email or password is asked for.
- A guest is tracked for a full hour with the phone locked, on iPhone and Android.
- A race's join code can't be used to watch, and its watch code can't be used to join.
- A runner can send their family a link that opens on their bib.
- An organiser can see when each bib was last heard from, and other people can't open that screen.
- Only admins can create races.
- Guest accounts are deleted 30 days after their last race ends.
- A guest never appears on the public casual map.
- A five-digit bib shows in full on the map, and runners close together can still be told apart.
- Existing accounts and older app versions work as before.
- A guest can delete their account and data.
