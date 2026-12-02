package nz.skelstar.dotwatcher.ui.start

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class TileLayoutTest {
    private val start = TileLayout.Starting

    private fun assertUsable(layout: TileLayout) {
        assertEquals(TileKind.entries.toSet(), layout.spans.keys)
        val spans = layout.spans.entries.toList()
        spans.forEach { (kind, s) ->
            assertTrue("$kind $s", s.x >= 0 && s.y >= 0 && s.x + s.w <= TILE_COLUMNS && s.size in kind.sizes)
        }
        spans.forEachIndexed { i, a ->
            spans.drop(i + 1).forEach { b -> assertTrue("$a $b", !a.value.overlaps(b.value)) }
        }
    }

    @Test fun `every starting size is allowed`() = assertUsable(start)

    @Test fun `a moved tile stays, and only what it covers moves`() {
        val moved = start.withMoved(TileKind.Help, TileSpan(4, 1, 1, 1))
        assertUsable(moved)
        assertEquals(TileSpan(4, 1, 1, 1), moved.spans[TileKind.Help])
        // Account was there: it goes to the first free square, at the start of the small tiles' row.
        assertEquals(TileSpan(0, 1, 1, 1), moved.spans[TileKind.Account])
        val others = TileKind.entries - TileKind.Help - TileKind.Account
        others.forEach { assertEquals(start.spans[it], moved.spans[it]) }
    }

    @Test fun `a gap the person leaves stays`() {
        val moved = start.withMoved(TileKind.Join, TileSpan(0, 20, 3, 2))
        assertEquals(20, moved.spans.getValue(TileKind.Join).y)
        assertEquals(start.spans[TileKind.Create], moved.spans[TileKind.Create])
    }

    @Test fun `a drop off the grid comes back onto it`() =
        assertEquals(TileSpan(3, 0, 3, 2), start.withMoved(TileKind.Join, TileSpan(9, -4, 3, 2)).spans[TileKind.Join])

    @Test fun `sizes step through and come back round`() {
        TileKind.entries.forEach { kind ->
            var layout = start
            repeat(kind.sizes.size) {
                layout = layout.withNextSize(kind)
                assertUsable(layout)
            }
            assertEquals(start.spans.getValue(kind).size, layout.spans.getValue(kind).size)
        }
    }

    @Test fun `growing at the right edge stays on the grid`() =
        assertEquals(TileSpan(4, 1, 2, 2), start.withNextSize(TileKind.Settings).spans[TileKind.Settings])

    @Test fun `saved and loaded is the same`() {
        val layout = start.withMoved(TileKind.Go, TileSpan(0, 0, 6, 3)).withNextSize(TileKind.Crew)
        assertEquals(layout, TileLayoutCodec.decode(TileLayoutCodec.encode(layout)))
    }

    @Test fun `what can't be read is nothing`() {
        assertNull(TileLayoutCodec.decode("not json"))
        assertNull(TileLayoutCodec.decode("""{"version":1,"tiles":[]}"""))
        assertNull(TileLayoutCodec.decode("""{"version":2}"""))
    }

    @Test fun `an empty list is the starting layout`() =
        assertEquals(start, TileLayoutCodec.decode("""{"version":2,"tiles":[]}"""))

    @Test fun `a bad list is made usable`() {
        val layout = TileLayoutCodec.decode(
            """{"version":2,"tiles":[
              {"id":"go","x":4,"y":0,"w":6,"h":3},
              {"id":"go","x":0,"y":9,"w":2,"h":2},
              {"id":"join","x":0,"y":0,"w":3,"h":2},
              {"id":"help","x":-3,"y":2000000000,"w":1,"h":1},
              {"id":"crew","x":0,"y":5,"w":9,"h":9},
              {"id":"jukebox","x":0,"y":0,"w":1,"h":1}
            ]}""",
        )!!
        assertUsable(layout)
        assertEquals(TileSize(6, 1), layout.spans.getValue(TileKind.Crew).size)
        assertEquals(MAX_TILE_ROW, layout.spans.getValue(TileKind.Help).y)
        assertEquals(TileSize(6, 3), layout.spans.getValue(TileKind.Go).size)
    }

    @Test fun `a tile new in an update doesn't move saved ones`() {
        val saved = start.spans.toList().filter { it.first != TileKind.News }
            .map { (kind, span) -> if (kind == TileKind.Help) kind to TileSpan(2, 1, 1, 1) else kind to span }
        val layout = TileLayout.checked(saved)
        assertUsable(layout)
        assertEquals(TileSpan(2, 1, 1, 1), layout.spans[TileKind.Help])
        assertEquals(TileSpan(0, 1, 1, 1), layout.spans[TileKind.News])
    }

    // Rows 100 apart, except that row 1 grew by 50.
    private val grid = GridMetrics(step = 100f, gap = 8f, tops = listOf(0, 100, 250, 350))
    private val tile = TileSpan(1, 0, 2, 1)

    @Test fun `a drop lands on the nearest square`() {
        assertEquals(tile, dropTarget(tile, 40f, 40f, grid))
        assertEquals(TileSpan(2, 1, 2, 1), dropTarget(tile, 60f, 60f, grid))
        assertEquals(TileSpan(1, 2, 2, 1), dropTarget(tile, 0f, 240f, grid))
    }

    @Test fun `a drop stays on the grid, at most two rows past the end`() {
        assertEquals(TileSpan(4, 5, 2, 1), dropTarget(tile, 5000f, 5000f, grid))
        assertEquals(TileSpan(0, 0, 2, 1), dropTarget(tile, -5000f, -5000f, grid))
    }

    @Test fun `a drop before the grid is drawn goes nowhere`() =
        assertEquals(tile, dropTarget(tile, 500f, 500f, GridMetrics()))
}
