package nz.skelstar.dotwatcher.groups

import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import nz.skelstar.dotwatcher.network.CreateSessionRequest
import nz.skelstar.dotwatcher.network.SessionMembership
import org.junit.Assert.assertEquals
import org.junit.Test

/** Who sees who as the server sends and takes it (server: CasualVisibility), read the way iOS's GroupRule reads it. */
class GroupRuleTest {
    private val json = Json { ignoreUnknownKeys = true }

    @Test fun `a missing rule is Everyone, an unknown one the strictest`() {
        assertEquals(GroupRule.Everyone, GroupRule.fromServer(null))
        assertEquals(GroupRule.Anon, GroupRule.fromServer("anon"))
        assertEquals(GroupRule.Organiser, GroupRule.fromServer("organiser"))
        assertEquals(GroupRule.Organiser, GroupRule.fromServer("teams"))
    }

    @Test fun `a membership carries its rule`() {
        val group = json.decodeFromString<SessionMembership>(
            """{"sessionId":"a","sessionName":"KP runs","inviteCode":"KMRTWX","role":"runner","displayName":"SK",
               "visibility":"anon"}"""
        )
        assertEquals(GroupRule.Anon, group.rule)
    }

    @Test fun `creating sends the length, and the rule only when it isn't Everyone`() {
        assertEquals(
            """{"sessionName":"KP runs","maxLengthHours":6}""",
            json.encodeToString(CreateSessionRequest(sessionName = "KP runs", maxLengthHours = 6)),
        )
        assertEquals(
            """{"sessionName":"KP runs","visibility":"organiser"}""",
            json.encodeToString(CreateSessionRequest(sessionName = "KP runs", visibility = GroupRule.Organiser.serverValue)),
        )
    }

    @Test fun `the strictest of several groups`() {
        fun group(visibility: String?) = SessionMembership("a", "A", "", "runner", "", visibility = visibility)
        assertEquals(GroupRule.Everyone, GroupRule.strictest(emptyList()))
        assertEquals(GroupRule.Anon, GroupRule.strictest(listOf(group(null), group("anon"))))
    }
}
