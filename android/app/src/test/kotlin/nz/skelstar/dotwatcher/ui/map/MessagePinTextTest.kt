package nz.skelstar.dotwatcher.ui.map

import nz.skelstar.dotwatcher.groups.GroupRule
import nz.skelstar.dotwatcher.network.MapMessagePin
import org.junit.Assert.assertEquals
import org.junit.Test

class MessagePinTextTest {
    private fun pin(author: String, raceNumber: String? = null) = MapMessagePin(
        id = "1", author = author, latitude = -41.17, longitude = 174.77, message = "Water here",
        createdAt = "2026-12-26T00:00:00Z", raceNumber = raceNumber,
    )

    @Test
    fun `a message is signed with initials, or the whole number in a group shown by number`() {
        assertEquals("Water here - SK", pin("SK").signedMessage())
        assertEquals("Water here - 214", pin("214", raceNumber = "214").signedMessage())
        assertEquals("Water here - NZL32", pin("NZL32", raceNumber = "NZL32").signedMessage())
    }

    @Test
    fun `the drop sheet says who the group's rule lets see the pin`() {
        fun first(rule: GroupRule, crewSees: Boolean) = goPinAudience(listOf("Rogaine"), crewSees, rule).lines().first()
        assertEquals("Only people in Rogaine can see this pin.", first(GroupRule.Everyone, true))
        assertEquals("Only you, the organiser and your crew in Rogaine can see this pin.", first(GroupRule.Anon, true))
        assertEquals("Only you and the organiser of Rogaine can see this pin.", first(GroupRule.Anon, false))
        assertEquals("Only you and the organiser of Rogaine can see this pin.", first(GroupRule.Organiser, true))
    }
}
