# Android start screen tiles

Bring the iOS start screen tiles to Android in four PRs. Written 2026-12-02 so any chat can continue from here.

## Read first
- `.ai/plans/whats-new.md`, "Tile library": every tile, its starting spot and its sizes. This is the spec.
- `.ai/mockups/tile-library.html`: a drawing of every size. Open it in a browser.
- iOS code to copy, all in `ios/DotWatcher/DotWatcher/`: `TileLibrary.swift` (rules), `StartTiles.swift` (grid, small
  tiles, edit mode), `LandingSigns.swift` (signs), `CrewViews.swift` (`CrewTile`), `ContentView.swift` (puts it together).
- iOS PR #463 (nearby tiles fit their two rows) was still open on 2026-12-02. Follow it for the nearby tile's look.

Android code is in `android/app/src/main/kotlin/nz/skelstar/dotwatcher/`:
- `ui/start/`: the grid, the tile rules and the small tiles (new in PR 1)
- `ui/session/SessionScreen.kt`: the start screen
- `ui/landing/SignButton.kt`: Go, Join, Create and nearby signs
- `ui/crew/CrewTile.kt`: crew; `ui/groups/GroupCards.kt`: group sign

## Working rules
- Branch from `staging`; PRs go into `staging`. No git worktrees. Commit only when the owner asks.
- Don't change the Android version number by hand.
- The Android SDK is not on the owner's Mac (gone since about 2026-11-24). CI (`android-gradle.yml`) builds the debug
  app on each pull request, and runs the unit tests from PR 3 on.

## PRs

### 1. Grid (branch `android-start-tiles`)
- [x] One 6-wide grid with 8dp gaps, in one scroll, in the iOS starting layout (`StartTileGrid`).
- [x] Tiles that aren't showing close up their rows; extra nearby runs push down what's under them (`shownTiles`, with
      unit tests).
- [x] Help, Account and Settings as 1x1 tiles, replacing the header icons. What's new for testers (`tile-edit`); it
      does nothing yet.
- [x] Help opens a help sheet (`res/raw/help.md`, adapted from iOS's `Help.md`).
- [x] Go fills 6x3 and shows how many crew are out. Join and Create side by side at 3x2.
- [x] The group sign is a tile above Go, shown only while you're in a group.
- [x] CI build passes (PR #464).
- [ ] Looked at on a phone: Go's hold inside the scroll, pull to refresh, large text, a narrow phone.

### 2. Sizes (branch `android-tile-sizes`, on top of PR 1)
- [x] Small tiles at 2x2 (icon, title, line).
- [x] Go at 2x2, 4x2 and 6x2. The sand bar is only on 6x3.
- [x] "Back to the map" at 2x2: the return arrow only.
- [x] Crew in the small tiles' look at 6x1, 2x2 and 4x2, with both badges.
- [x] Join and Create at 1x1 (icon only) and 2x2 (smaller sign).
- [x] Nearby at 4x2 (no line under the title). At 6x2 it must fit two rows.
- [x] CI build passes (PR #465).
- [ ] Looked at on a phone. Until PR 4, only the starting sizes can be seen: Crew 6x1 and nearby 6x2 are the changes.

### 3. Layout rules (branch `android-tile-layout`, on top of PR 2)
- [x] `TileLayout.kt`: sizes per tile, moving, stepping through sizes, and checking a saved layout.
- [x] `TileLayoutStore` saves `{ id, x, y, w, h }`, format version 2, in SharedPreferences (the app has no DataStore).
      The start screen loads it. Nothing saves yet: that is PR 4.
- [x] Unit tests, and a step in `android-gradle.yml` that runs all the app's unit tests.
- [x] CI build and tests pass (PR #466). One run failed to download JUnit and passed on a re-run.

### 4. Edit mode (testers only, `tile-edit`; branch `android-tile-edit`, on top of PR 3)
- [x] Enter by holding any tile except Go, or from Settings ("Edit start screen"). Back, or Done, leaves.
- [x] Tap selects; a round handle steps through sizes; a drag moves the selected tile, and scrolls anywhere else
      (decided 2026-12-03); Reset and Done in a bar.
- [x] Dashed grid squares behind the tiles, two spare rows at the bottom, solid backing behind faded tiles.
- [x] TalkBack actions for select and change size. Moving has no TalkBack action yet (nor on iOS).
- [ ] CI build and tests pass.
- [ ] Tried on a phone: hold, tap, drag, resize, scrolling on empty squares, Go's hold, pull to refresh.
- Not done: the screen doesn't scroll by itself when a tile is dragged to its edge; tiles don't animate as they move.

## Things to know
- Account features are already read: `repository.hasFeature("tile-edit")`. The note in `whats-new.md` saying they need
  adding back is out of date.
- Don't use intrinsic heights in the grid. The sign titles use `BoxWithConstraints`, which crashes when asked for one.
  The grid measures each tile once, with its squares as the smallest height it may be.
- So a tile must fill its smallest height: put the background on its outermost element and use `Arrangement` for
  spacing. `weight` would squash the content.
