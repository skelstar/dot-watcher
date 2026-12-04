# New group sheet: Plan

*DotWatcher, 4 December 2026. Status: mock-up only, nothing built.*

**Goal:** replace "Create a New Session" with a simple "New group" sheet.

- **Mock-up:** [`create-group-sheet.html`](../mockups/create-group-sheet.html). Open it in a browser.
- **Needs first:** `app-store-open-features` (groups on for everyone). This plan's branch starts from it.
- **Part of:** the App Store release, plan `app-store-public-release.md` on its own branch.

## Why

| Problem now | Fix |
|---|---|
| It says "session" | Say "group" |
| Eight boxes look like a code to enter | One normal name field |
| The name field changes when nearby is on | The same field every time |
| The event length text mentions replay | Show when the group ends, and what that means |
| It doesn't say who will see you | Say it above the Create button |
| The grey button doesn't say what's missing | Say what to add |
| Nothing shows the invite code afterwards | A "Group created" screen with Share |

## The sheet, top to bottom

1. **Title:** "New group", with Cancel on the left.
2. **Name:** 1 to 30 characters, any case.
3. **Ends after:** 3, 6, 12 or 24 hours, or 2, 3, 5 or 10 days. Starts on 12 hours.
   Below it: "Ends Sat 1:29 am. After that, members stop seeing each other by name."
4. **Let people nearby join:** off at first. "Off: people need your invite code."
   When on, it shows the range, map and entry code that exist today.
5. **Who sees you:** "Everyone in the group sees your name and location while you're out on Go."
6. **Create group:** always at the bottom. If it can't be used, a line above says why:
   - "Add a name"
   - "Allow location so people nearby can find you"
   - "Finish the entry code"
   - "No internet connection"

**After creating:** "Group created", with the name, invite code, **Share invite** and **Done**. Someone already out on
Go returns to the Go map after Done.

**If there's already a group:** keep the existing question, but say "group". Everything typed is kept.

## Build steps

### 1. Server (deploy first)
- [ ] Accept a name of 1 to 30 characters when nearby is off. Today it must be 4 to 8 letters, numbers, dashes or
      underscores.
- [ ] Keep the name as typed. Today those names become capitals.
- [ ] Keep invite codes as they are. They are made by the server, not from the name.
- [ ] Add tests: a normal name, a name that's too long, and the name an older phone sends.

Older phones keep working. New phones need this server, or long names are refused.

### 2. iPhone
- [ ] Rebuild `CreateSessionView.swift` as the new sheet.
- [ ] Use one name for both cases. Today there are two: `sessionCode` and `nearby.title`.
- [ ] Add 3 and 6 hours, and the end time.
- [ ] Keep the sheet open while creating, so errors show on it. Today it closes straight away.
- [ ] Add the "Group created" screen.
- [ ] Change "session" to "group" in the "already have an active session" question.
- [ ] Add demo scenes for the iOS preview workflow, so we get pictures without a Mac.

### 3. Android
- [ ] Make `CreateSessionDialog` in `SessionScreen.kt` match, as a sheet.
- [ ] Add "Ends after". Android has no length choice today.
- [ ] Send the length in `createSession`.
- [ ] Add the "Group created" screen.

### 4. Words elsewhere
- [ ] Check the Create tile, help text and Join screen for "session" and "run".

## Check before merging

- [ ] Create with nearby off, then on.
- [ ] Turn nearby on and off: the name stays.
- [ ] Try it with no location, no internet and a half-typed entry code.
- [ ] Try it with a group already running.
- [ ] Create while out on Go.
- [ ] Use large text and VoiceOver or TalkBack.
- [ ] Share the invite, and join from another phone.

## Questions

The mock-up uses these suggestions.

| # | Question | Suggestion |
|---|---|---|
| 1 | Are normal names OK for every group? | Yes, up to 30 characters |
| 2 | Should nearby start on or off? | Off, so being public is a choice |
| 3 | Is 12 hours the right default? | Yes, and add 3 and 6 hours |
| 4 | Do Android at the same time? | Yes |
| 5 | Show "Group created" after creating? | Yes, so the code is easy to share |
| 6 | Should watchers get a link from that screen too? | Not yet. The group page doesn't show Go runs, so a link would be empty |
