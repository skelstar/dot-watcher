package nz.skelstar.dotwatcher.groups

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class JoinLinkTest {
    @Test fun `an https join link gives its code`() {
        assertEquals("RIDGE7", JoinLink.codeFromUrl("https://dot-watcher.skelstar.io/join/ridge7"))
    }

    @Test fun `the app's own link gives its code`() {
        assertEquals("RIDGE7", JoinLink.codeFromUrl("dotwatcher://join/RIDGE7"))
    }

    @Test fun `the Play Store referrer carries the code`() {
        assertEquals("RIDGE7", JoinLink.codeFromReferrer("code=ridge7"))
        assertEquals("RIDGE7", JoinLink.codeFromReferrer("utm_source=web&code=RIDGE7"))
        assertNull(JoinLink.codeFromReferrer("utm_source=google-play&utm_medium=organic"))
        assertNull(JoinLink.codeFromReferrer(null))
    }

    @Test fun `other links and codes don't`() {
        assertNull(JoinLink.codeFromUrl("https://dot-watcher.skelstar.io/code/RIDGE7"))
        assertNull(JoinLink.codeFromUrl("https://dot-watcher.skelstar.io/crew/ABCDEFGH"))
        assertNull(JoinLink.codeFromUrl("dotwatcher://join/TOOLONG1"))
        assertNull(JoinLink.codeFromUrl(""))
    }
}
