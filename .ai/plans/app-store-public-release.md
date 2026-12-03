# Next App Store release: Plan

*DotWatcher, 4 December 2026. Status: nothing below is built.*

**Goal:** release the app on the App Store with groups on for everyone and no replay for watchers.

- **On the App Store now:** 1.4.2 (14 November 2026).
- **In the project now:** 1.4.22. The newest TestFlight tag is 1.4.23.
- **Users:** almost none. We can change things in one go and don't need to wait for people to update.

CI checks the builds and tests. Tick boxes as work lands: `- [ ]` → `- [x]`.

## Order of work

1. Make the web live-only.
2. Delete old session positions.
3. Open up features.
4. Fix safety gaps in groups.
5. Update the app text, website and policy.
6. Prepare the store page.
7. Submit and release.

Steps 1 to 4 can be separate PRs. Answer the **Before building** questions first.

## Open questions

### Before building

| # | Question | Suggestion |
|---|---|---|
| 1 | Should watchers see a trail behind each dot? | No trail in this release |
| 2 | How long do we keep session positions? | 7 days, like Go runs |
| 3 | Are any old races worth saving before we delete? | Export those first |
| 4 | Does admin replay stay? | Yes, and the privacy policy says so |
| 5 | Can signed-in session members still download recordings? | No, admin only |
| 6 | Which blocks go? See step 3 | `groups`, `create-groups` and `tile-edit` |
| 7 | Turn features on in settings, or delete the checks from the code? | Settings now, delete checks later |
| 8 | Can anyone create a group? | Yes, with a limit per person |
| 9 | Do we need a way to report someone? | Yes, an email link is enough for now |

### Before submitting

| # | Question | Suggestion |
|---|---|---|
| 10 | Which version number? | 1.5.0, as this is a big change |
| 11 | Does Android release at the same time? | Update its text too, release when ready |
| 12 | Who takes the screenshots, and on which phone? | Sean, on a large iPhone |
| 13 | How can Apple's reviewer try a group from another country? | A group with an invite code and a simulated runner |
| 14 | Does the device name need a privacy label? | Stop sending it, or check Apple's definitions |
| 15 | Release by hand or automatically after approval? | By hand |

## 1. Make the web live-only

Today, anyone with an invite code can download a session's whole recording without signing in. Hiding the replay
buttons would not stop that.

- [ ] Make the session map use only `/session-invites/{code}/locations`. Today `useSessionTimeline.ts` also loads
      `/recording` and `/recording/meta`.
- [ ] Remove the replay controls and play button from `SessionMapPage.tsx`.
- [ ] Remove the trace button, unless question 1 says otherwise.
- [ ] Remove the two public recording addresses in `SessionsController.cs` (`/session-invites/{code}/recording` and
      `/recording/meta`). Do this after the map stops using them.
- [ ] Limit `/sessions/{id}/recording` as question 5 decides.
- [ ] When a session has ended, stop sending positions and show "This session has ended".
- [ ] Keep `ReplayControls.tsx` if admin replay stays. `AdminRunReplayPage.tsx` uses it.
- [ ] Update `scripts/download-session.sh`. It uses the recording addresses.
- [ ] Mark `go-run-replay.md` as dropped.
- [ ] Update the READMEs and `docs/api-reference.html`.

**Done when:** a watcher sees live dots only, and the old recording addresses return 404.

## 2. Delete old session positions

Go runs are deleted after 7 days by default. Session positions have no automatic deletion that we found. Finished
groups are also deleted after 7 days, but only if they hold no positions and no route.

- [ ] Export anything chosen in question 3. **Deletion cannot be undone.**
- [ ] Add a cleanup to `CasualMaintenanceService.cs` for old session positions and routes.
- [ ] Decide what happens to imported recordings, and leave the demo session alone.
- [ ] Make sure a running session is never cleaned up.
- [ ] Add server tests.

**Done when:** positions from a session that ended more than 7 days ago are gone.

## 3. Open up features

| Block | What it does now | Plan |
|---|---|---|
| `crew`, `casual`, `events` | Server checks only the admin off switch | Keep the off switch |
| `groups` | On for chosen accounts | On for everyone |
| `create-groups` | On for chosen accounts | On for everyone |
| `tile-edit` | On for testers | Question 6 |

- [ ] Add the chosen names to the server's `Features:EnabledForAll` setting. No phone build is needed.
- [ ] Turn on `groups` and `create-groups` **together**. With only `groups`, people lose Create.
- [ ] Check whether the phones hide anything else by feature name.
- [ ] Keep the admin off switches, so a broken feature can be turned off quickly.
- [ ] Update `go-and-groups.md`, which says not to turn groups on for everyone yet.
- [ ] Test with a brand new account that has nothing granted.

**One risk we accept:** people still on 1.4.2 could be seen by name by their group, without any groups screens to
explain it. With almost no users, this is small. Turning groups on at release avoids most of it.

## 4. Fix safety gaps in groups

Open groups put strangers together, so these matter for Apple and for users.

- [ ] **Blocking on the Go map.** The server already hides blocked people from each other. But on iOS, the block
      action is only on the session map, so group members can't be blocked from the Go map. Add it there, and check
      Android.
- [ ] **Reporting.** We found no report button. Add what question 9 decides.
- [ ] **Closing a bad group.** Admin can delete a session. Check that this also removes a group's members cleanly.
- [ ] **Clear wording.** Before joining, say that everyone in the group sees you by name, wherever you are.
- [ ] **Limit group creation**, if question 8 says so.

## 5. Update the app, website and policy

**Privacy policy** (`client/src/LegalPage.tsx`)
- [ ] Say that group members see you by name, at any distance, while you are out on Go.
- [ ] Say that finding nearby runs uses your location.
- [ ] Say that "Find new crew" shows you to people within about 50 m who also have it on.
- [ ] Say how long Go runs and session positions are kept, and that admins can replay them (if so).
- [ ] Cover activity records, which are kept for 30 days by default.
- [ ] Cover the device name, which is sent with requests, if it stays.
- [ ] Remove replay for members and watchers.
- [ ] Update the "Last updated" date.

**Support page** (same file)
- [ ] Change Settings to **Account** for Blocked Users and Delete account.
- [ ] Explain how to leave a group and how to block or report someone.

**In the apps**
- [ ] Remove "A replay of the run is kept afterwards" and the other replay lines on iOS (`NearbyJoinViews.swift`,
      `ContentView.swift`, `CreateSessionView.swift`) and Android (`NearbyJoinSheets.kt`).
- [ ] Update help on both phones: remove "If groups are turned on for your account", add tiles and crew alerts, and
      check the old "Start Tracking" wording.

**Website**
- [ ] Replace the start screen picture and any wording that promises replay.

**Privacy labels**
- [ ] Compare the app's six declared data types with what it sends now. Update `PrivacyInfo.xcprivacy` and App Store
      Connect together if anything changes.

## 6. Prepare the store page

- [ ] **What's New** (required). Draft:
      > - Groups: join a group near you and see each other by name while you're out.
      > - Add crew in person: find people standing next to you.
      > - Get an alert when your crew goes out.
      > - A new start screen made of tiles.
      > - A fresh look, and lots of fixes.
- [ ] **Description:**
      - Replace "Location data is only shared with people you invite". It is no longer true.
      - Change "from Settings" to "from Account".
      - Fix "You be seen by" and "Visibility can changed".
      - Add groups and crew. Don't promise replay.
- [ ] **Screenshots:** look at the current five and retake any that are out of date. Apple lists medium and large
      iPhone sizes; check in App Store Connect whether one large set covers both. Suggested shots: start screen, Go
      map with crew, a group, adding crew, "Who can see me".
- [ ] **Keywords and promo text:** check them.
- [ ] **Support URL:** check that it points to `/support`.
- [ ] **Age rating:** live at 12+. Check that the answers still fit groups and contact with strangers.

The iOS preview workflow can make start screen pictures, but its map is blank because it has no map key. Take the map
shots on a phone.

## 7. Submit and release

- [ ] Make a demo account for Apple, plus a second account or simulated runner in a group with an invite code.
- [ ] Update the review notes. Start from `app-store-1.4.0-submission.md`, change Settings to Account, and add:
      > Groups: people who join a group see each other by name while they are out on Go. Nobody is tracked until they
      > press Go, and they can leave a group at any time. Anyone can be blocked.
- [ ] Attach a 30-second recording of Go, run and stop.
- [ ] Put the server and website live **before** submitting. Apple reads the policy and uses the live server.
- [ ] Remove the `jakkuu.local` exception from `Info.plist` (optional cleanup).
- [ ] Upload the build to TestFlight and test it with a new account: sign up, Go, create a group, join a group,
      block, stop, delete the account.
- [ ] In App Store Connect, create the version, attach the build and submit.
- [ ] After approval, release it. Check sign-up, Go and groups on the App Store copy.

**If something goes wrong:** switch the feature off in admin. The store version can't be rolled back, so a broken app
needs a new build.
