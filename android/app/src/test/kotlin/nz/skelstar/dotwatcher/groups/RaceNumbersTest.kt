package nz.skelstar.dotwatcher.groups

import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import nz.skelstar.dotwatcher.network.AuthenticatedUser
import nz.skelstar.dotwatcher.network.GuestJoinRequest
import nz.skelstar.dotwatcher.network.InviteDetails
import nz.skelstar.dotwatcher.network.JoinSessionRequest
import nz.skelstar.dotwatcher.network.NearbyEvent
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Scan and Run (.ai/plans/scan-and-run.md): race numbers as the server takes them, and the JSON that carries them.
 *  Uses the app's Retrofit Json settings: unknown keys ignored, defaults not written. */
class RaceNumbersTest {
    private val json = Json { ignoreUnknownKeys = true }

    @Test fun `a number keeps letters and digits, in capitals, up to six`() {
        assertEquals("NZL32", cleanRaceNumber("nzl 32"))
        assertEquals("214", cleanRaceNumber("#214"))
        assertEquals("ABCDEF", cleanRaceNumber("abcdefgh"))
    }

    @Test fun `a number is valid once cleaned and not empty`() {
        assertTrue(isValidRaceNumber("214"))
        assertTrue(isValidRaceNumber("NZL32"))
        assertFalse(isValidRaceNumber(""))
        assertFalse(isValidRaceNumber("nzl32"))
        assertFalse(isValidRaceNumber("1234567"))
    }

    @Test fun `a blank name isn't sent`() {
        assertNull(RaceEntry("214", "  ").nameToSend)
        assertEquals("Kiri", RaceEntry("214", " Kiri ").nameToSend)
    }

    @Test fun `how a group shows people reads unknown values as initials`() {
        assertEquals(GroupShownBy.Number, GroupShownBy.fromServer("number"))
        assertEquals(GroupShownBy.Initials, GroupShownBy.fromServer(null))
        assertEquals(GroupShownBy.Initials, GroupShownBy.fromServer("emoji"))
    }

    @Test fun `joining by code sends the number and name only when there are any`() {
        assertEquals("""{"role":"runner"}""", json.encodeToString(JoinSessionRequest(role = "runner")))
        assertEquals(
            """{"role":"runner","raceNumber":"214","name":"Kiri"}""",
            json.encodeToString(JoinSessionRequest(role = "runner", raceNumber = "214", name = "Kiri")),
        )
    }

    @Test fun `the nearby list says how a group shows people`() {
        val event = json.decodeFromString<NearbyEvent>(
            """{"id":"session-1","eyebrow":"Happening near you","title":"Ridge Run","subtitle":"Organised by Mia","shownBy":"number"}"""
        )

        assertEquals(GroupShownBy.Number, event.shownByChoice)
    }

    @Test fun `invite details from an older server join and show initials`() {
        val details = json.decodeFromString<InviteDetails>("""{"sessionName":"Hill reps","ownerDisplayName":"Mia"}""")

        assertTrue(details.canJoin)
        assertFalse(details.ended)
        assertEquals(GroupShownBy.Initials, details.asEvent("KMRTWX").shownByChoice)
    }

    @Test fun `a guest join sends the initials or the number it has`() {
        assertEquals(
            """{"inviteCode":"KMRTWX","requestId":"tap-1234567890abcdef","initials":"JT"}""",
            json.encodeToString(GuestJoinRequest("KMRTWX", "tap-1234567890abcdef", initials = "JT")),
        )
        assertEquals(
            """{"inviteCode":"KMRTWX","requestId":"tap-1234567890abcdef","raceNumber":"214"}""",
            json.encodeToString(GuestJoinRequest("KMRTWX", "tap-1234567890abcdef", raceNumber = "214")),
        )
    }

    @Test fun `a guest account says so, and an ordinary one from an older server isn't one`() {
        val guest = json.decodeFromString<AuthenticatedUser>("""{"userId":"u1","username":"g-x","displayName":"214","isGuest":true}""")
        val ordinary = json.decodeFromString<AuthenticatedUser>("""{"userId":"u2","username":"sam","displayName":"SK"}""")

        assertTrue(guest.isGuest)
        assertFalse(ordinary.isGuest)
    }

    @Test fun `invite details say whether guests can join`() {
        assertTrue(json.decodeFromString<InviteDetails>(
            """{"sessionName":"Ridge Run","ownerDisplayName":"Mia","allowGuests":true}""").allowGuests)
        assertFalse(json.decodeFromString<InviteDetails>("""{"sessionName":"Hill reps","ownerDisplayName":"Mia"}""").allowGuests)
    }

    @Test fun `a race's watch code can't join`() {
        val details = json.decodeFromString<InviteDetails>(
            """{"sessionName":"Ridge Run","ownerDisplayName":"Mia","canJoin":false,"canWatch":true,"shownBy":"number"}"""
        )

        assertFalse(details.canJoin)
    }
}
