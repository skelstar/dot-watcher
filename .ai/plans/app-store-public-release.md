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

Steps 1 to 4 can be separate PRs.

## Decisions (Sean, 4 December 2026)

1. Watchers can turn a trail on, separately for each runner.
2. Session positions are kept for 7 days.
3. Sean exports old races first, if needed.
4. Admin replay stays.
5. Only admins can download recordings.
6. These open to everyone: `groups`, `create-groups`, `crew`, `casual`, `events`.
7. Delete the checks and settings for those five from the code.
8. Anyone can create a group, one at a time. The server already enforces one active session per organiser.
9. Add a way to report someone.

`events` means finding, joining and hosting runs near you. `tile-edit` was not listed, so it stays testers-only.

Suggestions accepted the same day:

10. A trail goes back 30 minutes.
11. Go watch links get no trails in this release.
12. Reports go by email to the support address.
13. `tile-edit` stays testers-only.
14. Admin replay is for Go runs only. Admins can download Go runs. There is no group download for now; if one is
    needed, stitch the members' Go runs together.
15. The version is 1.5.0.
16. Android gets the same text updates and releases when ready.
17. Sean takes the screenshots on a large iPhone.
18. Apple's reviewer gets a group with an invite code and a simulated runner.
19. Keep sending the device name. Add it to the privacy policy, and check it against Apple's label definitions before
    submitting.
20. Release by hand after approval.
21. The 7-day cleanup never deletes imported recordings. They lose web replay for now; admin export stays.

There are no open questions.

## 1. Make the web live-only

Today, anyone with an invite code can download a session's whole recording without signing in. Hiding the replay
buttons would not stop that.

- [ ] Make the session map use only `/session-invites/{code}/locations`. Today `useSessionTimeline.ts` also loads
      `/recording` and `/recording/meta`.
- [ ] Remove the replay controls and play button from `SessionMapPage.tsx`.
- [ ] Replace the all-runners trace button with a trail switch for each runner, off by default.
- [ ] Add a server address for recent trail positions, limited to the last 30 minutes. The full recording is closed to
      watchers, so the trail can't come from there. The server must enforce the limit, not just the web page.
- [ ] Remove the two public recording addresses in `SessionsController.cs` (`/session-invites/{code}/recording` and
      `/recording/meta`). Do this after the map stops using them.
- [ ] Make `GET /sessions/{id}/recording` admin only. Members can use it today.
- [ ] When a session has ended, stop sending positions and show "This session has ended".
- [ ] Keep `ReplayControls.tsx` for admin replay. `AdminRunReplayPage.tsx` uses it.
- [ ] Session replay goes away for admins too, as it plays on the public page. Leave the existing admin session export
      alone.
- [ ] Add a **Download** button for each Go run on the admin page. The server already has
      `/admin/casual/runs/{runId}/recording`. Long runs can be cut short (`X-Truncated`), so fetch them in parts.
- [ ] Update `scripts/download-session.sh`. It uses the recording addresses.
- [ ] Mark `go-run-replay.md` as dropped.
- [ ] Update the READMEs and `docs/api-reference.html`.

**Done when:** a watcher sees live dots and optional short trails, and the old recording addresses return 404.

## 2. Delete old session positions

Go runs are deleted after 7 days by default. Session positions have no automatic deletion that we found. Finished
groups are also deleted after 7 days, but only if they hold no positions and no route.

To stitch a group run, download its members' Go runs within 7 days. After that the runs and the finished group's member
list are gone.

- [ ] Sean exports anything worth keeping. **Deletion cannot be undone.**
- [ ] Add a cleanup to `CasualMaintenanceService.cs` for old session positions and routes.
- [ ] Never delete imported recordings, or touch the demo session. Imported rows have no account
      (`runner_user_id` is NULL), so the cleanup must skip those rows and keep their session and route. Test this.
- [ ] Make sure a running session is never cleaned up.
- [ ] Add server tests.

**Done when:** positions from a session that ended more than 7 days ago are gone.

## 3. Open up features

| Block | What it does now | Plan |
|---|---|---|
| `crew`, `casual`, `events` | Open to all, with an admin off switch | Delete the checks and off switches |
| `groups`, `create-groups` | On for chosen accounts | On for everyone, delete the checks |
| `tile-edit` | On for testers | Keep for testers |

- [ ] **Server:** delete the checks for the five features, their off switches, and their use in
      `Features:EnabledForAll`.
- [ ] **Keep sending the five names** at sign-in and in `/me`. Phones already installed hide groups and Create
      without them. Stop only when no old build is in use.
- [ ] **iOS and Android:** delete the `groups` and `create-groups` checks. Review the crew, Go and nearby
      availability checks too; some may also handle being signed out or having no connection.
- [ ] **Admin page:** remove the five off switches and per-account boxes. Keep them for `tile-edit`.
- [ ] **Tests:** update or delete the flag tests (`CreateGroupsFlagTests`, `FeatureSwitchTests` and others).
- [ ] **Old plan:** update `go-and-groups.md`, which says not to turn groups on for everyone yet.
- [ ] Test with a brand new account that has nothing granted.

**What we give up:** without the off switches, turning off a broken feature means changing and redeploying the server.

**Old phones:** 1.4.2 came before groups. Someone on it could be seen by name by their group, with no groups screens
to explain it. With almost no users, this risk is small. Deploy this step close to release.

## 4. Fix safety gaps in groups

Open groups put strangers together, so these matter for Apple and for users.

- [ ] **Blocking on the Go map.** The server already hides blocked people from each other. But on iOS, the block
      action is only on the session map, so group members can't be blocked from the Go map. Add it there, and check
      Android.
- [ ] **Reporting.** We found no report button. Add one that emails the support address.
- [ ] **Closing a bad group.** Admin can delete a session. Check that this also removes a group's members cleanly.
- [ ] **Clear wording.** Before joining, say that everyone in the group sees you by name, wherever you are.
- [x] **One group per person.** Already enforced on the server.

## 5. Update the app, website and policy

**Privacy policy** (`client/src/LegalPage.tsx`)
- [ ] Say that group members see you by name, at any distance, while you are out on Go.
- [ ] Say that finding nearby runs uses your location.
- [ ] Say that "Find new crew" shows you to people within about 50 m who also have it on.
- [ ] Say how long Go runs and session positions are kept, and that admins can replay them.
- [ ] Cover activity records, which are kept for 30 days by default.
- [ ] Cover the device name and device ID, which are sent with requests and logged.
- [ ] Remove replay for members and watchers, and explain the short trail.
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
- [ ] Check whether `X-Device-Id` needs the Device ID label. It is not declared today. If it does, add it to
      `PrivacyInfo.xcprivacy` and App Store Connect.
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

**If something goes wrong:** fix and redeploy the server. The store version can't be rolled back, so a broken app needs
a new build.
