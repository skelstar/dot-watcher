# Who sees who: group rules — Plan

*DotWatcher, 9 December 2026. Status: server on prod (v1.22.0, #524/#525); iPhone in PR #526 (compiles, on a phone); Android not started.*

**Goal:** the organiser picks who in a group sees whom when making it. Today every group is "Everyone".

- **Mock-up:** [`group-rules.html`](../mockups/group-rules.html). Open it in a browser. Each rule is a picture of one
  member's map, with the same people in the same places.
- **Builds on:** [`go-and-groups.md`](go-and-groups.md) (its "Each group has a visibility rule" proposed Everyone and
  Race) and [`create-group-sheet.md`](create-group-sheet.md) (the New group sheet gets the choice).
- **Why now:** some events need the opposite of Everyone. In a rogaine, seeing anyone else, even as a grey dot,
  gives away route choices. The organiser still needs to see everyone, for safety.

## The rules

| Rule | Other members | Their crew in the group | The organiser | Nearby grey dot of a member |
|---|---|---|---|---|
| **Everyone** (default) | by initials (faint) | by initials | by initials | n/a (named) |
| **No names** | a "?" dot, at any distance | by initials | by initials | n/a |
| **Organiser only** | hidden | **hidden** | **hidden** | **hidden** |

The organiser sees every member by initials under every rule. Blocked people never appear, whatever the rule.

**Race was dropped** (9 Dec): it treated members as strangers (a grey dot within 5 km), too close to No names to
explain with one word and a picture. It can come back if someone asks. The mock-up still shows it.

**Outside the group nothing changes** under Everyone and No names: crew who aren't in the group and strangers' grey
dots show as usual. Hiding them would be a map filter for the viewer, not a group rule.

**Sharing several groups** with someone: Organiser only always wins (hidden); otherwise the most open rule among the
groups you share, named by the newest group that names them. Under No names the organiser sees members by name, and
members see the organiser by name.

### Organiser only, in detail

It's the first rule that can override crew and the nearby grey dots, so its edges matter:

- **Hidden from everyone but the organiser** while the group is active: other members, crew (in the group or not),
  other groups, and strangers' grey dots. Otherwise a rival could stay out of the group and follow your crew link or
  your grey dot.
- **You see nobody in the group,** crew included. People outside the group (crew who aren't in it, grey dots of
  strangers) still show: seeing them gives nothing away.
- **It wins over other groups.** In an Everyone group with mates as well, you are still hidden until the rogaine ends.
- **Routes** (`CasualRouteRef`) go only to people who see you named, so the organiser alone gets them.
- **Crew alerts** ("Mia is out", "N of your crew is out now") leak no position, but would say you're out. Open
  question 4.
- **When it ends,** crew see each other again, and the usual nearby rules apply.

## Build steps

### 1. Server (deploy first)

- [x] `app_sessions.visibility`: `everyone` (default, so existing groups are unchanged), `anon`, `organiser`
      (`GroupVisibility`). Set on `POST /sessions`; returned on memberships (every member), the join responses and
      the nearby list (`/me/events/nearby`).
- [x] `CasualVisibility.ForViewer`: a `GroupTie` per person the viewer shares groups with (`LookInGroup`,
      `CombineTies`), plus everyone in an active Organiser only group with the organisers allowed to see them.
      No names members come back as `nearby` dots with `inGroup: true`, at any distance, no name, id or route.
- [x] Changing the rule: `PUT /sessions/{id}/visibility`, owner only, only towards stricter (`409` otherwise).
- [x] Crew alerts: no `crew_joined` about someone in an Organiser only group. "N of your crew is out" counts
      from the live list, so it already leaves them out.
- [x] Older phones: every new rule is more private than Everyone, so an older phone joining one is safe; it just
      can't say the rule, and draws No names dots as ordinary grey dots. It can't create one either.
- [x] API reference (`docs/api-reference.html`) and tests (`GroupRulesTests`, one in `NotificationsTests`).

### 2. iPhone

PR #526 (`group-rules-ios` → staging). Compiles (iOS preview), tried on a phone (`GroupRules.swift` holds the rule,
its words and the pictures):

- [x] New group sheet: "Who sees who", three pictures in a row with one word each, Everyone selected. Under it a
      member's map beside yours for the chosen rule, and one line (`GroupRulePicker`).
- [x] The "Who sees you" line and the "After that, …" line follow the rule.
- [x] Join sheet: a chip with the rule's picture, the member's map larger, and one line. Organiser only's line is
      highlighted. Everyone's sheet is unchanged.
- [x] Group card: the rule as a chip and a line; the organiser's card has "Make stricter" (confirmed, can't undo).
- [x] "Who can see me": each group's line follows its rule; "My crew" says "Not while you're in …" under
      Organiser only. "Your groups" says each rule decides when any group isn't Everyone.
- [x] Go map: No names members are the "?" dot edged in the group yellow ("Someone in your group").
- [x] Demo scenes `newGroupRules`, `joinNoNames`, `joinOrganiser`, added to the iOS preview workflow.
- [x] Help: "Who sees who".

Also in #526, found while trying it on a phone:

- [x] New group sheet: Done above the keyboard, the return key and a tap on the header put the keyboard away.
- [x] "Before you go" is always short: a line each for crew, each group (by its rule) and people nearby, and
      "Change who can see me" opens the switches (mock-up "Before you go", option 1).
- [x] End group: a bordered red button at the bottom of the organiser's card.
- [x] Simulator (`tools/simulator`): buttons that can't be pressed (the app in the background) look greyed out.
- [x] iOS preview workflow: 20 min for screenshots, and a failed build prints the compiler's errors.

**Picking this up again (10 Dec):**

1. Try Organiser only end to end on prod: your phone makes the group, simulator phones (`./start-simulator.sh
   --prod`) press **Go** and then **Join group** with the invite code. Not the top **Join** row: that's the old
   session join, which never goes out on Go and so never shows on the Go map.
2. Check a member's view too (needs a second real phone, or the simulator additions below).
3. Merge #526, then a staging → main release; phone builds go out separately (TestFlight).

Open, not started: the simulator could offer the rule when it creates a group and show what one of its phones
sees; its old **Join** row could be relabelled "Join session (old way)". The join sheet's **Join group** is still
below the fold at half height (as it always was for Everyone).

### 3. Android

- [x] The rule (`groups/GroupRule.kt`), its pictures and the picker on the New group sheet
      (`ui/groups/GroupRulePictures.kt`, `NewGroupSheet.kt`).
- [x] The join sheet's rule chip, line and picture.
- [ ] "Who sees who" in the organiser's group sheet, and the member's card line.
- [ ] "Before you go" and "Who can see me" by rule; the anon dot on the Go map.
- [ ] Help: "Who sees who".

## Decisions (9 December 2026, were open questions)

1. **"?" means** dots without initials ("No names").
2. **Organiser only: members don't see the organiser.** A later "show me to members" switch for the organiser.
3. **Changing the rule:** only tightened after creation, in the organiser's group sheet.
4. **Crew alerts under Organiser only:** none while the person is in an Organiser only group.
5. **Teams:** not in the first version; it needs teams inside a group.
6. **More than one organiser** ("staff code"): later.

Still open: a runner's own web watch link keeps working while they're in an Organiser only group. It's their choice
to share it, so it's left alone for now.

## Not in this plan

- Watchers on the web. The group's web page doesn't show people on Go.
- Teams, staff codes, and a per-person override.
