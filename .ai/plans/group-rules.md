# Who sees who: group rules — Plan

*DotWatcher, 9 December 2026. Status: plan and mock-up, nothing built.*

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
| **Race** | grey dot within 5 km, as anyone else | by initials | by initials | as usual |
| **Organiser only** | hidden | **hidden** | **hidden** | **hidden** |

The organiser sees every member by initials under every rule. Blocked people never appear, whatever the rule.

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

- [ ] `sessions.visibility`: `everyone` (default, so existing groups are unchanged), `anon`, `race`, `organiser`.
      Set on `POST /sessions`; returned on memberships, the nearby list and the join preview.
- [ ] `CasualVisibility.ForViewer`: take each live entry's strictest active group rule and the viewer's relation
      to it (member, organiser, neither), and apply the table above. Pure, so unit tests cover every row, plus
      overlapping groups and blocks.
- [ ] Changing the rule after creating: only towards stricter (open question 3).
- [ ] Older phones: every new rule is more private than Everyone, so an older phone joining one is safe; it just
      can't say the rule. It can't create one either.
- [ ] API reference and tests.

### 2. iPhone

- [ ] New group sheet: "Who sees who", four pictures in a 2x2 grid with one word each, Everyone selected. Under it a
      member's map beside yours for the chosen rule, and one line.
- [ ] The "Who sees you" line and the "After that, …" line follow the rule.
- [ ] Join sheet: a chip with the rule's picture, the member's map larger, and one line. Organiser only's line is
      highlighted: "Nobody else in this group can see you, not even your crew. Only Mia can, until 7 pm."
- [ ] Group sheet and "Who can see me": the rule as a picture and a line.
- [ ] Draw "?" dots (no initials) for No names.
- [ ] Demo scenes for each rule on the New group and join sheets.

### 3. Android

- [ ] The same, once Android has the New group sheet.

## Open questions

1. **What "?" means.** The mock-up assumes dots without initials ("No names"). Or did you mean a count of members
   out, with no dots?
2. **Organiser only: do members see the organiser?** The mock-up hides them, as you'd want in a rogaine. A marshal
   may want to be seen. *Suggestion:* hidden; a later "show me to members" switch for the organiser.
3. **Changing the rule.** Earlier race-privacy notes decided a group's level can only be tightened after creation.
   *Suggestion:* keep that, in the organiser's group sheet.
4. **Crew alerts under Organiser only.** *Suggestion:* send none while the person is in an Organiser only group.
5. **Teams.** A rogaine team of 2 to 5 will want to see each other. *Suggestion:* not in the first version; it needs
   teams inside a group.
6. **More than one organiser.** The earlier notes had a "staff code" giving other organisers the organiser's view.
   *Suggestion:* later.

## Not in this plan

- Watchers on the web. The group's web page doesn't show people on Go.
- Teams, staff codes, and a per-person override.
