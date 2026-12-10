---
name: DotWatcher
description: Live location for the people you choose, on a start screen of signs.
colors:
  sign-navy: "#1F3350"
  sign-sand: "#F2EFE4"
  sign-cream: "#F6F1E4"
  sign-orange: "#F28C28"
  sign-ink: "#1F2A3D"
  go-green: "#34C759"
  status-green: "#2E9E5B"
  status-green-light: "#CDEBD6"
  tracking-red: "#D0282F"
  tracking-red-deep: "#A81E25"
  group-yellow: "#FACC15"
  group-yellow-edge: "#CA8A04"
  warning-orange: "#E07800"
  stranger-grey: "#9EA3A8"
  self-blue: "#2563EB"
  system-blue: "#007AFF"
  topo-green: "#A6D583"
typography:
  sign-title-go:
    fontFamily: "Space Mono, monospace"
    fontSize: "44px"
    fontWeight: 400
  sign-title:
    fontFamily: "Space Mono, monospace"
    fontSize: "28px"
    fontWeight: 400
  sign-subtitle:
    fontFamily: "Space Mono, monospace"
    fontSize: "13px"
    fontWeight: 400
  sign-eyebrow:
    fontFamily: "Space Mono, monospace"
    fontSize: "11px"
    fontWeight: 400
  headline:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "22px"
    fontWeight: 700
  title:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "17px"
    fontWeight: 600
  body:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "17px"
    fontWeight: 400
  footnote:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "13px"
    fontWeight: 400
  caption:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "12px"
    fontWeight: 400
rounded:
  sign: "0px"
  status: "8px"
  picture: "9px"
  card: "12px"
  code-box: "14px"
  chip: "999px"
spacing:
  grid-gap: "8px"
  tile-inset: "10px"
  sheet-edge: "20px"
  section: "24px"
components:
  sign-go:
    backgroundColor: "{colors.sign-navy}"
    textColor: "{colors.sign-sand}"
    typography: "{typography.sign-title-go}"
    rounded: "{rounded.sign}"
  sign-alt:
    backgroundColor: "{colors.sign-cream}"
    textColor: "{colors.sign-navy}"
    typography: "{typography.sign-title}"
    rounded: "{rounded.sign}"
  sign-accent:
    backgroundColor: "{colors.sign-orange}"
    textColor: "{colors.sign-ink}"
    typography: "{typography.sign-title}"
    rounded: "{rounded.sign}"
  status-ready:
    backgroundColor: "{colors.status-green-light}"
    textColor: "{colors.status-green}"
    rounded: "{rounded.status}"
  status-tracking:
    backgroundColor: "{colors.tracking-red}"
    textColor: "#FFFFFF"
    rounded: "{rounded.status}"
  button-go:
    backgroundColor: "{colors.go-green}"
    textColor: "#FFFFFF"
    typography: "{typography.title}"
    height: "48px"
  rule-chip:
    backgroundColor: "#F2F2F7"
    typography: "{typography.footnote}"
    rounded: "{rounded.chip}"
    padding: "4px 10px 4px 4px"
---

# Design System: DotWatcher

## Overview

**Creative North Star: "The Signal Post"**

The start screen is a post of a few bold signs, each saying one thing, read at a glance from arm's length by someone
about to head off. Signs are square-edged blocks of flat colour, lettered in Space Mono, laid on a fixed grid. They
don't decorate; they point. Anything that matters (starting or stopping sharing) is a hold, not a tap, so a pocket
can't do it.

Past the start screen the post steps back. Sheets and forms are each platform's own: iOS forms and sheets, Android
Material sections and bottom sheets, in Red Hat Text. Colour there is kept for meaning: group yellow means "your
group", orange means "look at this", red means "tracking". The map and its dots carry the rest.

Calm is the rule for every screen past the signs. The organiser's old group card, with many controls at one level and
the same explanation said twice, is the cautionary example: one clear action per screen, details one tap away.

**Key Characteristics:**
- A 6-column grid of square-edged signs with an 8pt gap; every tile is exactly its squares.
- Space Mono for signs, Red Hat Text for everything else.
- Navy, cream and orange signs; the server can swap the whole palette, never part of it.
- Native sheets and forms past the start screen, quiet and sectioned.
- Holds for Go and Stop; taps for everything else.

## Colors

A sign painter's set (navy, cream, orange on sand) for the start screen, and a few colours with fixed meanings
everywhere else.

### Primary
- **Sign Navy** (#1F3350): the Go sign's ground, and the lettering on cream signs. The app's anchor colour.
- **Sign Orange** (#F28C28): the accent sign: groups, nearby events, Back to the map. Also the organiser's flag in
  the who-sees-who pictures.

### Neutral
- **Sign Cream** (#F6F1E4): Join, Create and the small tiles (crew, status, account).
- **Sign Sand** (#F2EFE4): lettering and bar on the Go sign.
- **Sign Ink** (#1F2A3D): lettering on the orange sign.

### Meaning colours
- **Go Green** (#34C759): the Go button in "Before you go", and nothing else.
- **Status Green** (#2E9E5B) on **Status Green Light** (#CDEBD6): the Status tile's "ready".
- **Tracking Red** (#D0282F), pulsing to **Tracking Red Deep** (#A81E25): the Status tile while tracking.
- **Group Yellow** (#FACC15, used at 35% as a fill) with **Group Yellow Edge** (#CA8A04): a group's join area on
  the map, the circle round your group in "Who can see me", and the edge of a "No names" dot.
- **Warning Orange** (#E07800): what's missing on a form ("Add a name"), and warnings such as an exposed start area.
  Organiser only's join line sits on orange at 14%.
- **Stranger Grey** (#9EA3A8): a dot with no name. With a "?" and the group yellow edge it is a "No names" member.
- **Self Blue** (#2563EB): your own dot, always. Other people hash into an 8-colour set (red, green, amber,
  purple, pink, teal, orange) that never reuses it.
- **System Blue** (#007AFF) and **Topo Green** (#A6D583): from the app icon. Android's Material theme uses them
  as primary and secondary; iOS uses the system tint.

### Named Rules
**The Whole Palette Rule.** A palette from the server replaces every sign colour at once and fades in over 600ms. A
partial or unknown palette is ignored, so a bad one can never break the screen.

**The Colour Means Something Rule.** Past the start screen, colour appears only to say group, warning or tracking.
Everything else is the platform's own ink and surfaces.

## Typography

**Sign Font:** Space Mono Regular (Bold only for the Status tile's "ready"), monospace fallback. Monospaced so a
title's width depends only on its length; titles shrink to fit, down to 24pt, then end in "…".

**App Font:** Red Hat Text in four weights (Regular, Medium, SemiBold, Bold), on every text style on both
platforms, scaling with Dynamic Type and Android font size.

### Hierarchy
- **Sign title, Go** (Regular, 44pt): the Go sign only.
- **Sign title** (Regular, 28pt): every other sign.
- **Sign subtitle** (Regular, 13pt) and **eyebrow** (Regular, 11pt): one short line each.
- **Headline** (Bold, 22pt; Android headlineSmall Bold): sheet titles such as "Before you go", "Group created".
- **Title** (SemiBold, 17pt; Android titleSmall/titleMedium SemiBold): form labels ("Name", "Ends after") and
  section rows.
- **Body** (Regular, 17pt): sentences.
- **Footnote** (Regular, 13pt; Android bodySmall) and **caption** (12pt; labelSmall): explanations under a control,
  in the secondary colour.

**The One Sentence Rule.** The text under a control is one plain sentence that says what happens and to whom.

## Layout

The start screen is one scroll of tiles on a 6-column grid of squares with an 8pt gap. A tile's size is a whole
number of squares (1x1, 2x1, 2x2, 4x2, 6x1, 6x2, 6x3); the grid never grows to fit a tile, and tiles float to the
top. The person can rearrange tiles in edit mode, where the grid's squares show.

Sheets use a 20pt edge and 24pt between sections on iOS forms; Android sheets use 20dp edges, section titles over
rounded cards, and 14-16dp between rows. Forms keep the primary action pinned at the bottom, below the scrolling
content, with the line that says what's missing just above it.

## Elevation & Depth

Flat. Signs have no shadows; contrast does the work. A sign gets a 1pt edge in its own lettering colour only when
its colour is under 3:1 against the screen (or when the palette says so). Sheets use the platform's own layering
(iOS sheet, Android ModalBottomSheet with tonal surfaces); no custom shadows are drawn anywhere.

## Shapes

- **Signs:** square corners (0). The post's signs are boards, not buttons.
- **Status tile:** 8pt corners at 2x1; square at 1x1.
- **Who-sees-who pictures:** 9pt corners.
- **Cards and picker options:** 12pt corners (Android section cards, rule options, the join line's highlight).
- **Invite code box:** 14pt corners, 2pt dashed edge (6 on, 4 off).
- **Chips:** capsules (the rule chip, count badges).

## Components

### Signs
The start screen's tiles: flat colour, Space Mono, an icon drawn with one shared stroke (6.5 units on a 56-unit box)
on the right. Go is Navy with Sand; Join, Create and small tiles are Cream with Navy; the accent sign is Orange with
Ink. Pressed: the tile's own lettering colour laid over it at 8%. Go fills as it's held instead.

### Status tile
"ready" in bold Status Green on Status Green Light, or "tracking" in white on Tracking Red that pulses and glows
(still under Reduce Motion). Not a button.

### Group sheet (organiser)
Sections, not a card: the name and "Ends 17:58 · 10 h 40 m left", then **Who can join** (map, Use my location /
Choose on map, join area, entry code, invite code with Share), **Who sees who**, **Notifications**, and End group on
its own at the bottom in red. iOS: a Form in a NavigationStack. Android: section titles over 12dp cards.

### New group sheet
A faded tile preview, then the name (keyboard up at once), Ends after, nearby joining, Who sees who, and the join
notification. The footer says who sees you, then what's missing in Warning Orange, then the full-width Create group
button. It turns into "Group created" with the invite code and Share invite.

### Who-sees-who picture
One member's map drawn on a 160 x 104 grid: the same six people in the same places, so only the rule changes.
Named dots (initials), faint dots (Everyone, 22% fill), "?" dots with the yellow edge (No names), dashed rings for
people hidden (Organiser only); your dot in Self Blue; the organiser's orange flag. Decorative: hidden from
screen readers, the label beside it carries the meaning.

### Rule picker and rule chip
Three option cards (picture plus one word) with a 1.5pt outline, 2.5pt in the accent colour when chosen; under them
the chosen rule's sentence and "A member sees" beside "You see". The chip is a capsule with a small picture and the
rule's name, for the join sheet.

### Before you go
Short by default: one line each for crew, each group and people nearby, with a coloured dot (crew orange, group
yellow, stranger grey) in an outlined 14pt box, and "Change who can see me ›" to open the switches. Then Share for
and the Go Green button.

## Do's and Don'ts

### Do:
- **Do** keep signs square-cornered, flat, and lettered in Space Mono at 44pt (Go) or 28pt (others).
- **Do** use each platform's own sheets, forms, switches and sections past the start screen, in Red Hat Text.
- **Do** put one clear action on each screen and move detail one tap away (a row that opens a page or folds open).
- **Do** say what's missing in Warning Orange (#E07800) just above a disabled primary button.
- **Do** use Group Yellow (#FACC15 at 35%, edge #CA8A04) only for groups, and Self Blue (#2563EB) only for your
  own dot.
- **Do** make Go and Stop holds.

### Don't:
- **Don't** build busy sheets: many controls at one level, the same explanation twice, or a stack of bordered boxes
  (the old organiser card).
- **Don't** make look-alike controls: a picture or preview that looks tappable (block taps on the New group tile
  preview), or a tappable thing that reads as plain text.
- **Don't** change one sign colour on its own; a palette is all or nothing.
- **Don't** carry the signs' navy, cream and Space Mono into sheets and forms.
