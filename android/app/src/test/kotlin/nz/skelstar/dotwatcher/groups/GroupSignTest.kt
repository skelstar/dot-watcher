package nz.skelstar.dotwatcher.groups

import nz.skelstar.dotwatcher.network.SessionMembership
import org.junit.Assert.assertEquals
import org.junit.Test

class GroupSignTest {
    private fun group(isOwner: Boolean, owner: String? = "Kiri", raceNumber: String? = null) = SessionMembership(
        sessionId = "s1", sessionName = "Hunua 50k", inviteCode = "K7Q4", role = "runner", displayName = "Sam",
        ownerDisplayName = owner, isOwner = isOwner, raceNumber = raceNumber,
    )

    @Test fun `your own group is just GROUP`() {
        assertEquals("GROUP", groupSignHeader(1))
    }

    @Test fun `a group someone else organised is GROUP JOINED`() {
        assertEquals("GROUP JOINED", groupSignHeader(1, joined = true))
    }

    @Test fun `several groups are counted`() {
        assertEquals("3 GROUPS", groupSignHeader(3, joined = true))
    }

    @Test fun `your own group with when it ends`() {
        assertEquals("Yours · ends 21:36", groupSignLine(group(isOwner = true), "21:36"))
    }

    @Test fun `a group someone else organised, by their name`() {
        assertEquals("Kiri's · ends Sun 18:00", groupSignLine(group(isOwner = false), "Sun 18:00"))
    }

    @Test fun `a group shown by number adds the joiner's number`() {
        assertEquals(
            "Kiri's · Number 214 · ends 12:00",
            groupSignLine(group(isOwner = false, raceNumber = "214"), "12:00"),
        )
    }

    @Test fun `no organiser name or end time from an older server`() {
        assertEquals("Joined", groupSignLine(group(isOwner = false, owner = null), null))
        assertEquals("Joined", groupSignLine(group(isOwner = false, owner = " "), null))
    }
}
