# App Store submission checklist: DotWatcher 1.5.0

*4 December 2026. Step 7 of `app-store-public-release.md`. The store text is in `app-store-1.5.0-listing.md`. Based on
`app-store-1.4.0-submission.md`.*

## Decisions (Sean, 4 December 2026)

- No simulated runner. Apple gets two accounts in one group and is asked to use two devices. Neither the demo
  runner (DW, which groups skip) nor bot-dots (anonymous dots only) can be a named group member.
- The first account is `appletest@gmail.com`, which should already be on prod. Sean checks it.
- Keep the `jakkuu.local` ATS exception in `Info.plist`. Device builds need it to reach the local server, and it
  only allows plain HTTP to that one local name.

## Before submitting

1. [ ] **Merge and deploy** #486, #487, #489, #490 and #491 (through staging to main). Apple reads the live privacy
       policy and tests against the live server.
   - [ ] Export old races before #487 goes out. Deletion can't be undone.
   - [ ] Check https://dot-watcher.skelstar.io/privacy shows "Last updated 12 Dec 2026".
2. [ ] **Demo accounts**
   - [ ] `appletest@gmail.com`: on the admin page's Users tab, and its password works.
   - [ ] A second account, e.g. `appletest2@gmail.com`, with a different display name.
   - [ ] Both in crew with each other? Not needed: the group does it. Leave them out of each other's crew, so the
         reviewer sees the group, not crew.
3. [ ] **Review group**, made the day you submit
   - [ ] Sign in as `appletest@gmail.com`, create a group named "App Review", event length **10 days** (the longest).
   - [ ] Sign in as the second account and join it with the invite code.
   - [ ] Write the invite code into the notes below.
   - [ ] If review takes longer than 10 days, make a new group and update the notes in App Store Connect.
4. [ ] **TestFlight test** on a phone with a brand new account (not a tester, nothing granted):
       sign up, Go, create a group, join a group from a second phone, see each other by name, block, report (the
       email opens), stop, leave the group, delete the account.
5. [ ] **Version**: iOS `MARKETING_VERSION` and Android `projectVersionName` are set to **1.5.0** (decision 15), on
       branch `app-store-text-policy`. Pull main first: the build number is the commit count.
6. [ ] **Archive and upload**: Product > Archive > Distribute App > **App Store Connect** (not TestFlight Internal
       Only). Optional: Organizer > Generate Privacy Report, and compare with the eight data types in
       `PrivacyInfo.xcprivacy`.

## In App Store Connect

7. [ ] Create version **1.5.0** and attach the build.
8. [ ] Paste the store text from `app-store-1.5.0-listing.md`, and do its App Privacy, Support URL and age rating
       checks.
9. [ ] **App Review Information**: sign-in required, with both accounts, and these notes (fill in the blanks):

```
DotWatcher shares a runner's live location with their crew and groups during a run. Background location is the core feature, because the phone is usually locked in a pocket while running.

Tracking only starts when the user holds Go on the start screen and taps Go on "Before you go". They can stop at any time by holding Stop, and sharing always stops on its own after the time they choose (24 hours at most).

Groups: people who join a group see each other by name while they are out on Go. Nobody is tracked until they press Go, and they can leave a group at any time. Anyone can be blocked or reported: touch and hold their dot on the map. Reports go by email to our support address.

Demo accounts (both already in the group "App Review", invite code ______):
1. appletest@gmail.com / ______
2. ______ / ______

To see the group working, use two devices:
1. Sign in to account 2 on the second device. Hold Go, then tap Go.
2. Sign in to account 1 on the first device. Hold Go, then tap Go.
Each map shows the other person by name. Touch and hold their dot to see Block and Report.

To join a group with a code, tap Join on the start screen and enter the invite code.

Blocked users and Delete account are under Account on the start screen.
```

10. [ ] **Attachment**: a 30-second screen recording of Go, running, and Stop (helps with guideline 2.5.4).
11. [ ] **Export compliance** should skip itself (`ITSAppUsesNonExemptEncryption` = false).
12. [ ] **Release**: choose **manually release this version** (decision 20). Then Add for Review > Submit.

## After approval

13. [ ] Release it.
14. [ ] On the App Store copy: sign up, Go, join a group, block.
15. [ ] Leave the review group to end on its own, or delete it from the admin page.

## If it is rejected

The message names the guideline. Likely ones:

- **2.5.4 / 5.1.1**: background location. Point to the recording and the notes.
- **1.2**: user-generated content and strangers. Point to block and report on the map, and the support inbox. Apple
  expects reports to be acted on within 24 hours.
- **5.1.2**: privacy labels that don't match the manifest.
- **2.1**: the reviewer couldn't sign in or saw nothing. Check the accounts and that the group hasn't ended.

Fix the server and redeploy if the problem is there. The store version can't be rolled back, so a broken app needs a
new build.
