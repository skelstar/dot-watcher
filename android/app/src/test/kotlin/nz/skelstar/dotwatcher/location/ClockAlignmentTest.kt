package nz.skelstar.dotwatcher.location

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.Duration
import java.time.Instant

class ClockAlignmentTest {
    @Test
    fun `the wait is counted from the fix, not from the clock`() {
        // Fixed 8 s before it was posted at :02; the next post is at :15, 13 s after this one.
        val fixedAt = Instant.parse("2026-12-31T08:59:54Z")
        val now = Instant.parse("2026-12-31T09:00:02Z")

        val next = nextExpectedAt(fixedAt, now, 15)

        assertEquals(Duration.ofSeconds(13), Duration.between(fixedAt, next))
    }

    @Test
    fun `the next position is always after this one, by no more than the interval`() {
        val fixedAt = Instant.parse("2026-12-31T08:59:54Z")
        val mark = Instant.parse("2026-12-31T09:00:00Z")

        listOf(mark, mark.plusMillis(1), mark.plusMillis(14_999)).forEach { now ->
            val wait = Duration.between(fixedAt, nextExpectedAt(fixedAt, now, 15))
            assertTrue("$now: $wait", wait > Duration.ZERO && wait <= Duration.ofSeconds(15))
        }
    }
}
