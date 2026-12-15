package nz.skelstar.dotwatcher.ui.map

import kotlin.math.abs
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Race-number tags on the map (.ai/plans/scan-and-run.md): which tags group, and where grouped tags go. */
class RaceTagLayoutTest {
    @Test fun `runners far apart each keep their tag beside their dot`() {
        val offsets = RaceTagLayout.offsets(mapOf("214" to ScreenPoint(0f, 0f), "87" to ScreenPoint(200f, 0f)))

        assertEquals(RaceTagLayout.ALONE, offsets["214"])
        assertEquals(RaceTagLayout.ALONE, offsets["87"])
    }

    @Test fun `close runners group, and anyone close to one of them joins`() {
        val groups = RaceTagLayout.groups(
            mapOf("a" to ScreenPoint(0f, 0f), "b" to ScreenPoint(30f, 0f), "c" to ScreenPoint(60f, 0f), "far" to ScreenPoint(300f, 0f))
        ).map { it.sorted() }.sortedBy { it.size }

        assertEquals(listOf(listOf("far"), listOf("a", "b", "c")), groups)
    }

    @Test fun `grouped tags sit flush, in the dots' left-to-right order, up and to the right`() {
        val dots = mapOf("left" to ScreenPoint(0f, 0f), "right" to ScreenPoint(20f, 0f))
        val offsets = RaceTagLayout.offsets(dots)
        val tip = { id: String -> ScreenPoint(dots.getValue(id).x + offsets.getValue(id).x, dots.getValue(id).y + offsets.getValue(id).y) }
        val left = tip("left")
        val right = tip("right")

        // One tag height apart across the tags: their long edges touch.
        assertEquals(RaceTagLayout.TAG_HEIGHT, kotlin.math.hypot(right.x - left.x, right.y - left.y), 0.01f)
        // The left dot's tag is the one further left.
        assertTrue(left.x < right.x)
        // Both above the dots (screen y grows down).
        assertTrue(left.y < 0 && right.y < 0)
        // Each tag moved away from its dot, so a line joins them.
        assertTrue(abs(offsets.getValue("left").x) + abs(offsets.getValue("left").y) > 20f)
    }
}
