package nz.skelstar.dotwatcher.ui.map

import nz.skelstar.dotwatcher.network.RunnerPosition
import org.junit.Assert.assertEquals
import org.junit.Test
import java.time.Instant

/** When a dot fades and then looks disconnected, for each pace its phone can send at. */
class PinAgeTest {
    private val sent = Instant.parse("2026-12-31T09:00:00Z")

    private fun stateAfter(ageSeconds: Long, intervalSeconds: Long?): PinState = pinSpecFor(
        position = RunnerPosition(
            runnerName = "SK", latitude = 0.0, longitude = 0.0, timestamp = "2026-12-31T09:00:00+00:00",
            nextExpectedAt = intervalSeconds?.let { sent.plusSeconds(it).toString() },
        ),
        currentUserName = "AL",
        now = sent.plusSeconds(ageSeconds),
        ringStep = null,
    ).state

    @Test
    fun `the usual pace, or none given, keeps the usual limits`() {
        // 4: a first position sent just before a 15 s mark.
        listOf(15L, 4L, null).forEach { interval ->
            assertEquals(PinState.Live, stateAfter(30, interval))
            assertEquals(PinState.Stale, stateAfter(31, interval))
            assertEquals(PinState.Disconnected, stateAfter(61, interval))
        }
    }

    @Test
    fun `someone on a long trip isn't late until a 5 minute update is missed`() {
        assertEquals(PinState.Live, stateAfter(300, 300))
        assertEquals(PinState.Live, stateAfter(315, 300))
        assertEquals(PinState.Stale, stateAfter(316, 300))
        assertEquals(PinState.Disconnected, stateAfter(346, 300))
    }

    @Test
    fun `someone on satellite isn't late until a 90 second update is missed`() {
        assertEquals(PinState.Live, stateAfter(105, 90))
        assertEquals(PinState.Stale, stateAfter(106, 90))
        assertEquals(PinState.Disconnected, stateAfter(136, 90))
    }
}
