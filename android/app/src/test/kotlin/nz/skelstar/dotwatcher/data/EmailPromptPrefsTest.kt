package nz.skelstar.dotwatcher.data

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** When "Add your email" is asked (.ai/plans/password-reset.md): a full account that needs one, at most once a day. */
class EmailPromptPrefsTest {
    private val now = 1_800_000_000_000L

    @Test fun `an account that already has a confirmed email is never asked`() {
        assertFalse(EmailPromptPrefs.shouldAsk(needsEmail = false, isGuest = false, lastAskedAt = null, now = now))
    }

    @Test fun `a guest is never asked`() {
        assertFalse(EmailPromptPrefs.shouldAsk(needsEmail = true, isGuest = true, lastAskedAt = null, now = now))
    }

    @Test fun `a full account that needs an email is asked the first time`() {
        assertTrue(EmailPromptPrefs.shouldAsk(needsEmail = true, isGuest = false, lastAskedAt = null, now = now))
    }

    @Test fun `it isn't asked again within a day, and is after`() {
        val day = EmailPromptPrefs.INTERVAL_MS
        assertFalse(EmailPromptPrefs.shouldAsk(true, false, lastAskedAt = now - 60_000, now = now))
        assertFalse(EmailPromptPrefs.shouldAsk(true, false, lastAskedAt = now - day + 1, now = now))
        assertTrue(EmailPromptPrefs.shouldAsk(true, false, lastAskedAt = now - day, now = now))
    }
}
