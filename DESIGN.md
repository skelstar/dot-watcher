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
  web-muted: "#4A5568"
  web-step-orange: "#B35A00"
  web-rule: "rgba(31, 51, 80, .18)"
  web-cream-hover: "#EFE8D6"
  web-orange-hover: "#F49A3E"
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
  web-promise-title:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "clamp(34px, 3.9vw, 56px)"
    fontWeight: 700
    lineHeight: 1.06
    letterSpacing: "-0.03em"
  web-section-title:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "clamp(30px, 3.4vw, 46px)"
    fontWeight: 700
    lineHeight: 1.05
    letterSpacing: "-0.02em"
  web-door-title:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "clamp(28px, 2.8vw, 40px)"
    fontWeight: 700
    lineHeight: 1.05
    letterSpacing: "-0.02em"
  web-close-title:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "clamp(24px, 2.6vw, 34px)"
    fontWeight: 700
    lineHeight: 1.15
    letterSpacing: "-0.02em"
  web-rule-title:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "22px"
    fontWeight: 700
    lineHeight: 1.1
  web-step-numeral:
    fontFamily: "Space Mono, ui-monospace, Menlo, monospace"
    fontSize: "32px"
    fontWeight: 700
    lineHeight: 0.9
  web-step-title:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "21px"
    fontWeight: 700
  web-lede:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "clamp(18px, 1.6vw, 21px)"
    fontWeight: 400
  web-body:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "17px"
    fontWeight: 400
    lineHeight: 1.5
  web-small:
    fontFamily: "Red Hat Text, system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 400
rounded:
  sign: "0px"
  status: "8px"
  picture: "9px"
  card: "12px"
  code-box: "14px"
  chip: "999px"
  web-phone: "30px"
spacing:
  grid-gap: "8px"
  tile-inset: "10px"
  sheet-edge: "20px"
  section: "24px"
  web-edge: "clamp(20px, 4.5vw, 64px)"
  web-section: "112px"
  web-section-narrow: "80px"
  web-door-gap: "24px"
  web-max-width: "1340px"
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
  web-promise-sign:
    backgroundColor: "{colors.sign-navy}"
    textColor: "{colors.sign-sand}"
    typography: "{typography.web-promise-title}"
    rounded: "{rounded.sign}"
    padding: "60px 56px 48px"
  web-door-crew:
    backgroundColor: "{colors.sign-cream}"
    textColor: "{colors.sign-navy}"
    typography: "{typography.web-door-title}"
    rounded: "{rounded.sign}"
    padding: "36px 40px 30px"
  web-door-crew-hover:
    backgroundColor: "{colors.web-cream-hover}"
  web-door-group:
    backgroundColor: "{colors.sign-orange}"
    textColor: "{colors.sign-ink}"
    typography: "{typography.web-door-title}"
    rounded: "{rounded.sign}"
    padding: "36px 40px 30px"
  web-door-group-hover:
    backgroundColor: "{colors.web-orange-hover}"
  web-close-sign:
    backgroundColor: "{colors.sign-navy}"
    textColor: "{colors.sign-sand}"
    typography: "{typography.web-close-title}"
    rounded: "{rounded.sign}"
    padding: "44px 56px"
  web-step-numeral:
    textColor: "{colors.web-step-orange}"
    typography: "{typography.web-step-numeral}"
    width: "52px"
  web-phone-shot:
    backgroundColor: "{colors.sign-navy}"
    rounded: "{rounded.web-phone}"
    width: "220px"
  web-section-title:
    textColor: "{colors.sign-navy}"
    typography: "{typography.web-section-title}"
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

### The web landing page

The public home page (`client/src/LandingPage.tsx`) is the start screen grown to the web: a navy promise sign on top,
then two doors (cream for you and your crew, orange for organising a group), then a quiet page of plain steps, real
app screenshots and rule pictures, and a navy closing sign with the store badges. It is a companion to the apps
(PRODUCT.md), not a design lead: everything above this subsection is the authority, and where the two ever disagree
the apps win. The web sections below record only what the landing page adds or translates.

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

### Web landing page
The page ground is Sign Cream (#F6F1E4) and the reading ink is Sign Navy (#1F3350). The web adds:
- **Web Muted** (#4A5568): step text, captions, rule and FAQ answers, the footer.
- **Web Step Orange** (#B35A00): the step numerals only; Sign Orange is too light to letter on cream.
- **Web Rule** (rgba(31, 51, 80, .18)): every 1px hairline below the doors.
- **Web Cream Hover** (#EFE8D6) and **Web Orange Hover** (#F49A3E): the crew and group doors under the pointer.
- Selection is Sign Orange with Sign Ink lettering.

**The Quiet Below The Doors Rule.** Solid sign colour appears in exactly three places: the promise sign, the two
doors and the closing sign. Everything between them sits on cream, divided only by 1px Web Rule hairlines.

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

### Web landing page
Both families are self-hosted from `client/public/landing/fonts` (woff2, latin and latin-ext subsets,
`font-display: swap`): Space Mono 400 and 700, Red Hat Text as one variable file (300 to 700). On the web Space Mono
is set Bold, for sign titles and section titles; Red Hat Text carries everything read (17px, line-height 1.5).
- **Promise title** (Space Mono Bold, clamp(34px, 3.9vw, 56px), 1.06, -0.03em, max 28ch, balanced): the h1 only.
- **Section title** (Space Mono Bold, clamp(30px, 3.4vw, 46px), 1.05, -0.02em): one per section, over a 1px rule.
- **Door title** (Space Mono Bold, clamp(28px, 2.8vw, 40px), 1.05, -0.02em).
- **Closing line** (Space Mono Bold, clamp(24px, 2.6vw, 34px), 1.15, max 26ch, balanced).
- **Rule title** (Space Mono Bold, 22px) and **step numeral** (Space Mono Bold, 32px, Web Step Orange).
- **Step title** (Red Hat Text Bold, 21px); **lede** (clamp(18px, 1.6vw, 21px), max 46ch); **body** (17px, measure
  52 to 66ch); **small** (14px: captions, footer).

## Layout

The start screen is one scroll of tiles on a 6-column grid of squares with an 8pt gap. A tile's size is a whole
number of squares (1x1, 2x1, 2x2, 4x2, 6x1, 6x2, 6x3); the grid never grows to fit a tile, and tiles float to the
top. The person can rearrange tiles in edit mode, where the grid's squares show.

Sheets use a 20pt edge and 24pt between sections on iOS forms; Android sheets use 20dp edges, section titles over
rounded cards, and 14-16dp between rows. Forms keep the primary action pinned at the bottom, below the scrolling
content, with the line that says what's missing just above it.

### Web landing page
One column, max 1340px, with a page edge of clamp(20px, 4.5vw, 64px). The doors sit 24px under the promise sign with
a 24px gap; content sections are 112px apart (80px at 860px and under). Each half is steps beside phones
(`1fr auto`, 64px gap); steps are a 52px numeral column and 36px apart, and any follow-on note sits under the steps
in the same column, indented 64px to the step text. In-page links land sections 16px below the top (scroll-margin-top), with smooth scrolling (off
under reduced motion).

Breakpoints:
- **1100px:** the phones move under the steps, indented 64px to line up with the step text.
- **860px:** the nav links hide; the promise sign stacks with its badges below; the doors stack (16px gap); phones
  become two up at min(220px, 50% - 8px).
- **640px:** the numeral column narrows to 40px and the indents drop; the three rule pictures stack (max 320px wide);
  FAQ rows stack; the demo link takes its own line.

## Elevation & Depth

Flat. Signs have no shadows; contrast does the work. A sign gets a 1pt edge in its own lettering colour only when
its colour is under 3:1 against the screen (or when the palette says so). Sheets use the platform's own layering
(iOS sheet, Android ModalBottomSheet with tonal surfaces); no custom shadows are drawn anywhere.

The web landing page is flat too: no box-shadow anywhere. Depth comes from sign colour against cream, a 4px navy
edge on the crew door, and the 14px orange band on the promise and closing signs.

## Shapes

- **Signs:** square corners (0). The post's signs are boards, not buttons.
- **Status tile:** 8pt corners at 2x1; square at 1x1.
- **Who-sees-who pictures:** 9pt corners.
- **Cards and picker options:** 12pt corners (Android section cards, rule options, the join line's highlight).
- **Invite code box:** 14pt corners, 2pt dashed edge (6 on, 4 off).
- **Chips:** capsules (the rule chip, count badges).

On the web landing page: signs and doors are square (0); the phone outline is 30px corners with a 5px navy edge;
the wordmark's app icon is 9px; door list markers are 9px filled circles in the door's lettering colour. Lines are
1px Web Rule hairlines, the doors' 2px rule above their "go" line, and the 14px orange bands.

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

### Web landing page components

#### Promise sign
The Go sign at page width: Sign Navy, Sand lettering, square, padding 60px 56px 48px (48px 28px 32px at 860px). A
14px Sign Orange band across the top draws in from the left once on load (scaleX 0 to 1, 0.9s,
cubic-bezier(.16, 1, .3, 1)); under reduced motion it is simply there. Promise title and lede on the left, store
badges stacked at the right, bottom-aligned.

#### Doors
Two square signs side by side, each a link to its half: title, one sentence (18px, max 44ch), three facts (16px,
9px round markers), then a "go" line in Space Mono Bold 16px over a 2px rule in the lettering colour, naming the half
and its step count, with the app's double chevrons at the right. Crew: Sign Cream with a 4px Sign Navy edge, lettered
navy; hover Web Cream Hover. Group: solid Sign Orange (4px edge in the same orange), lettered Sign Ink; hover Web
Orange Hover. Hover fades 0.2s; off under reduced motion.

#### Double chevrons
The Go sign's chevrons (two strokes in a 40 x 56 box, 6.5 stroke, round caps), 19 x 26px. They nudge as ArrowNudge
does in the app: two quick 7px pushes right, then a rest, every 3.5s. Still under reduced motion. Single-line
arrows (square caps, 2.6 stroke) move 4px right on hover of their link instead.

#### Watcher strip and demo link
One line between two 1px rules under the doors: a Space Mono bold lead-in, one sentence, and the demo link. The demo
link is bold Red Hat Text with a 2px Sign Orange underline (offset 4px) and an arrow; it drops to its own line at
640px.

#### Steps
A plain numbered list: Space Mono Bold 32px numerals in Web Step Orange in a 52px column, a 21px bold title, muted
text. No boxes, no fills, no outlines.

#### Phone screenshots
Real screenshots from the iOS preview workflow's demo scenes, 220px wide in a plain phone outline: 5px Sign Navy
border, 30px corners, navy behind. No notch, buttons or device chrome. Optional 14px muted caption under. A video
clip that already carries its own phone frame sits at the same width with no outline of ours.

#### Rule pictures
Three side by side (one column at 640px): a 220 x 90 map tile (#E8EFDF) with the group's area as a Group Yellow
ellipse at 28% and a thin 1.25 solid edge, then the rule's Space Mono title and one sentence. Everyone shows named
coloured dots; No names shows Stranger Grey dots with a white "?"; Organiser only shows no dots and "Members hidden".
Decorative (aria-hidden); the text carries the meaning.

#### Store badges
The official App Store badge (52px; 40px in the top bar), live. Google Play is shown greyed (grayscale, 45% opacity),
not clickable, with "Android: closed beta" in 12px Space Mono capitals under it.

#### Closing sign
Sign Navy with a 14px Sign Orange top edge, padding 44px 56px (32px 28px at 860px): one Space Mono line ("Free on
iPhone. Android is in closed beta.") and the store badges, wrapping as needed.

#### Focus
Every focusable thing on the page gets a 3px Sign Orange outline, 3px offset.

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

### Web landing page
- **Do** keep solid sign colour to the promise sign, the two doors and the closing sign; divide everything else with
  1px rgba(31, 51, 80, .18) hairlines.
- **Do** show real app screenshots in the plain 5px navy, 30px-corner outline.
- **Do** keep Google Play greyed and unclickable with "Android: closed beta" until Android is public.
- **Do** turn off the band draw, chevron nudge, arrow and hover transitions under reduced motion.
- **Don't** draw fake phone hardware (notches, buttons, bezels) or mock up app screens in HTML when a real screenshot
  exists.
- **Don't** put outlined or filled boxes round steps, rules or FAQ answers below the doors.
- **Don't** letter text in Sign Orange (#F28C28) on cream; use #B35A00, and only for step numerals.
