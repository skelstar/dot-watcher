package nz.skelstar.dotwatcher.ui.start

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class TileLibraryTest {
    private fun shown(missing: Set<TileKind> = emptySet(), events: Int = 0, goIsShort: Boolean = false, groups: Int = 1) =
        shownTiles(StartingLayout, if (events > 1) events else 0, goIsShort, groups) {
            it !in missing && (it != TileKind.Event || events > 0)
        }

    private fun List<ShownTile>.y(kind: TileKind, index: Int = 0) = first { it.kind == kind && it.index == index }.span.y

    @Test fun `no two starting tiles overlap or leave the grid`() {
        val spans = StartingLayout.values.toList()
        spans.forEachIndexed { i, a -> spans.drop(i + 1).forEach { b -> assertTrue("$a $b", !a.overlaps(b)) } }
        assertTrue(spans.all { it.x >= 0 && it.x + it.w <= TILE_COLUMNS })
        assertEquals(TileKind.entries.toSet(), StartingLayout.keys)
    }

    @Test fun `rows close up with no group and nothing nearby`() {
        val tiles = shown(missing = setOf(TileKind.Group))
        assertEquals(3, tiles.y(TileKind.Go))
        assertEquals(6, tiles.y(TileKind.Join))
        assertEquals(6, tiles.y(TileKind.Create))
    }

    @Test fun `back to the map is a row shorter`() {
        val tiles = shown(missing = setOf(TileKind.Group), goIsShort = true)
        assertEquals(2, tiles.first { it.kind == TileKind.Go }.span.h)
        assertEquals(5, tiles.y(TileKind.Join))
    }

    @Test fun `open nearby runs get a row each and push join and create down`() {
        val tiles = shown(events = 2)
        assertEquals(7, tiles.y(TileKind.Event, 0))
        assertEquals(TileSpan(0, 8, 6, 1), tiles.first { it.kind == TileKind.Event && it.index == 1 }.span)
        assertEquals(9, tiles.y(TileKind.Event, 2))
        assertEquals(10, tiles.y(TileKind.Join))
        assertEquals(10, tiles.y(TileKind.Create))
    }

    @Test fun `a closed nearby tile is one tile`() {
        val tiles = shown(events = 1)
        assertEquals(1, tiles.count { it.kind == TileKind.Event })
        assertEquals(8, tiles.y(TileKind.Join))
    }

    @Test fun `each group after the first makes a 6x2 group sign a row taller and pushes go down`() {
        // The starting layout with the group sign at 6x2, and everything under it a row lower.
        val layout = StartingLayout.mapValues { (_, s) -> if (s.y >= 4) s.copy(y = s.y + 1) else s } +
            (TileKind.Group to TileSpan(0, 3, 6, 2))
        val one = shownTiles(layout, 0, false, 1) { true }
        val three = shownTiles(layout, 0, false, 3) { true }
        assertEquals(2, one.first { it.kind == TileKind.Group }.span.h)
        assertEquals(4, three.first { it.kind == TileKind.Group }.span.h)
        assertEquals(one.y(TileKind.Go) + 2, three.y(TileKind.Go))
        assertEquals(one.y(TileKind.Join) + 2, three.y(TileKind.Join))
    }

    @Test fun `a 6x1 group sign doesn't grow`() = assertEquals(shown(groups = 1), shown(groups = 3))

    @Test fun `a missing tile beside others closes nothing`() {
        assertEquals(2, shown(missing = setOf(TileKind.News)).y(TileKind.Crew))
    }
}
