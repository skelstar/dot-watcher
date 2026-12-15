package nz.skelstar.dotwatcher.ui.casual

import java.time.Instant
import nz.skelstar.dotwatcher.network.SessionMembership
import org.junit.Assert.assertEquals
import org.junit.Test

/** A guest's Go map (.ai/plans/scan-and-run.md): the race's watch link and "Sent … ago". */
class ShareRaceTest {
    private fun race(watchCode: String? = "KMRTWXBD", raceNumber: String? = "214") = SessionMembership(
        sessionId = "s1", sessionName = "Ridge Run 50k", inviteCode = "KMRTWX", role = "runner", displayName = "214",
        watchCode = watchCode, raceNumber = raceNumber,
    )

    @Test fun `a race is watched by its watch code, opened on the runner's number`() {
        assertEquals(
            "https://dw.example/code/KMRTWXBD?follow=214",
            raceWatchUrl(race(), "https://dw.example/"),
        )
    }

    @Test fun `a group without a watch code or number is watched by its invite code`() {
        assertEquals(
            "https://dw.example/code/KMRTWX",
            raceWatchUrl(race(watchCode = null, raceNumber = null), "https://dw.example"),
        )
    }

    @Test fun `when the last position was sent`() {
        val now = Instant.parse("2026-12-15T09:00:00Z")
        assertEquals("Not sent yet", lastSentText(null, now))
        assertEquals("Sent just now", lastSentText(now.minusSeconds(4), now))
        assertEquals("Sent 25 s ago", lastSentText(now.minusSeconds(25), now))
        assertEquals("Sent 3 min ago", lastSentText(now.minusSeconds(200), now))
    }
}
