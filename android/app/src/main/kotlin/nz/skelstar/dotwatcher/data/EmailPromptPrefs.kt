package nz.skelstar.dotwatcher.data

import android.content.Context

/**
 * "Add your email" (.ai/plans/password-reset.md): without a confirmed address a forgotten password can't be reset, so a
 * full account that has none is asked for one, at most once a day, so "Not now" isn't nagged. People who dismissed it
 * can still add it from the account sheet. Matches iOS's `EmailPrompt`.
 */
object EmailPromptPrefs {
    const val INTERVAL_MS = 24L * 60 * 60 * 1000

    private const val FILE = "dotwatcher_email_prompt"
    private const val KEY_ASKED_AT = "asked_at"

    /** The rule, with no Android in it so it can be unit-tested: only a full account that needs an email, and not
     *  again within a day of the last time it was asked. */
    fun shouldAsk(needsEmail: Boolean, isGuest: Boolean, lastAskedAt: Long?, now: Long): Boolean {
        if (!needsEmail || isGuest) return false
        return lastAskedAt == null || now - lastAskedAt >= INTERVAL_MS
    }

    fun lastAskedAt(context: Context): Long? {
        val prefs = prefs(context)
        return if (prefs.contains(KEY_ASKED_AT)) prefs.getLong(KEY_ASKED_AT, 0L) else null
    }

    fun markAsked(context: Context, now: Long) {
        prefs(context).edit().putLong(KEY_ASKED_AT, now).apply()
    }

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(FILE, Context.MODE_PRIVATE)
}
