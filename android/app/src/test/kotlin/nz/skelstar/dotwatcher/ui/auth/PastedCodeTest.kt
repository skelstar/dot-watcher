package nz.skelstar.dotwatcher.ui.auth

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

// First launch's Paste (.ai/plans/scan-and-run.md): the race's web page copies its /join/ link.
class PastedCodeTest {
    @Test fun `a join link gives its code`() {
        assertEquals("RIDGE7", inviteCodeFromPasted("https://dot-watcher.skelstar.io/join/ridge7"))
    }

    @Test fun `a join link with a trailing slash or query still does`() {
        assertEquals("RIDGE7", inviteCodeFromPasted(" https://dot-watcher.skelstar.io/join/RIDGE7/?from=web \n"))
    }

    @Test fun `six letters and digits on their own are a code`() {
        assertEquals("RIDGE7", inviteCodeFromPasted(" ridge7 "))
    }

    @Test fun `anything else isn't`() {
        assertNull(inviteCodeFromPasted("hello there"))
        assertNull(inviteCodeFromPasted("https://dot-watcher.skelstar.io/code/RIDGE7X"))
        assertNull(inviteCodeFromPasted(""))
    }
}
