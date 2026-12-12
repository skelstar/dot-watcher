# New group sheet: Plan

*DotWatcher, 4 December 2026. Status: decided, nothing built.*

**Goal:** replace "Create a New Session" with a simple "New group" sheet.

- **Mock-up:** [`create-group-sheet.html`](../mockups/create-group-sheet.html). Open it in a browser.
- **Needs first:** groups on for everyone (PR #489, merged).
- **Part of:** the App Store release, plan `app-store-public-release.md`.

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
2. **Name:** 1 to 30 characters, any case. It has the keyboard as soon as the sheet opens.
3. **Ends after:** 3, 6, 12 or 24 hours, or 2, 3, 5 or 10 days. Starts on 12 hours.
   Below it: "Ends Sat 1:29 am. After that, members who aren't your crew no longer see who you are."
4. **Let people nearby join:** off at first. "Off: people join with an invite code. You'll get it after creating the group."
   When on, it shows the range, map and entry code that exist today. The entry code switch says
   "Ask people nearby for a code", and when on: "4 to 8 letters or numbers. Only works inside the yellow area. Your
   invite code is separate and works anywhere." (The entry code can be printed or said aloud; the invite code can't,
   because it joins from anywhere.)
5. **Get a notification when someone joins (in app):** off at first. When on, the organiser gets a notification each time someone
   joins (see [`server-notifications.md`](server-notifications.md)). It can be changed later in the group's sheet.
6. **Who sees you:** "Everyone in the group sees your name and location while you're out on Go."
7. **Create group:** always at the bottom. If it can't be used, a line above says why:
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
- [x] Make `CreateSessionDialog` in `SessionScreen.kt` match, as a sheet (`ui/groups/NewGroupSheet.kt`).
- [x] Add "Ends after". Android has no length choice today.
- [x] Send the length in `createSession`.
- [x] Add the "Group created" screen.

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

## Decisions (Sean, 4 December 2026)

All six follow the mock-up. There are no open questions.

1. Normal names are OK for every group, up to 30 characters.
2. "Let people nearby join" starts off, so being public is a choice.
3. 12 hours stays the default, and 3 and 6 hours are added.
4. Android gets the new sheet at the same time.
5. "Group created" shows after creating, with the invite code and a Share button.
6. No watcher link on that screen yet. The group's web page doesn't show people on Go, so the link would be empty.
