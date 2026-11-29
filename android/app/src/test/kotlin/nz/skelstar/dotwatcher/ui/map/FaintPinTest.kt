package nz.skelstar.dotwatcher.ui.map

import kotlinx.serialization.json.Json
import nz.skelstar.dotwatcher.network.CasualPosition
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Group members who aren't crew are drawn in a pale, solid version of their colour. */
class FaintPinTest {
    private val json = Json { ignoreUnknownKeys = true }

    @Test
    fun faintColor_liftsEachChannelSixtyPercentTowardWhite_andStaysOpaque() {
        // Red #DC2626: 220 + 35 * 0.6 = 241 (0xF1); 38 + 217 * 0.6 = 168 (0xA8).
        assertEquals(0xFFF1A8A8.toInt(), faintColor(0xFFDC2626.toInt()))
        assertEquals(0xFFFFFFFF.toInt(), faintColor(0xFFFFFFFF.toInt()))
    }

    @Test
    fun inGroup_isReadFromTheServer_andDefaultsToFalse() {
        val member = json.decodeFromString<CasualPosition>(
            """{"runnerName":"Bobby","latitude":-41.0,"longitude":174.0,"timestamp":"2026-11-29T09:00:00+00:00","inGroup":true}""",
        )
        val crew = json.decodeFromString<CasualPosition>(
            """{"runnerName":"AL","latitude":-41.0,"longitude":174.0,"timestamp":"2026-11-29T09:00:00+00:00"}""",
        )
        assertTrue(member.inGroup)
        assertFalse(crew.inGroup)
    }
}
