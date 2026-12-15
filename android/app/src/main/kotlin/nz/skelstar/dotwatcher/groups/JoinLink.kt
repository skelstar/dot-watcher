package nz.skelstar.dotwatcher.groups

import java.net.URI

/**
 * Group invite codes in links (.ai/plans/scan-and-run.md, step 5): `https://<web host>/join/{CODE}`, which a race's QR
 * code and web page carry, and `dotwatcher://join/{CODE}`, the web page's "Installed? Open in the app" (a browser won't
 * open an App Link from a page on the same site). Pure Kotlin, so it can be unit-tested. Matches iOS's `InviteLink`.
 */
object JoinLink {
    const val CODE_LENGTH = 6
    const val APP_SCHEME = "dotwatcher"

    /** The code, upper case, or null when [raw] isn't six letters and digits. */
    fun normalize(raw: String?): String? =
        raw?.trim()?.uppercase()?.takeIf { code -> code.length == CODE_LENGTH && code.all { it in 'A'..'Z' || it in '0'..'9' } }

    /** The code in a `/join/{CODE}` or `dotwatcher://join/{CODE}` link, or null for anything else. The host of an https
     *  link isn't checked: App Links already limit which hosts reach the app. */
    fun codeFromUrl(url: String?): String? {
        if (url.isNullOrBlank()) return null
        val uri = runCatching { URI(url.trim()) }.getOrNull() ?: return null
        val parts = buildList {
            if (uri.scheme.equals(APP_SCHEME, ignoreCase = true)) uri.host?.let(::add)
            addAll(uri.path.orEmpty().split('/').filter { it.isNotEmpty() })
        }
        if (parts.size != 2 || !parts[0].equals("join", ignoreCase = true)) return null
        return normalize(parts[1])
    }

    /** A code in pasted text: a link as above, or the six characters on their own. Null when it's neither. */
    fun codeFromPasted(text: String): String? = codeFromUrl(text) ?: normalize(text)

    /** The code in the Play Store's install referrer, which the race's web page sets to `code=RIDGE7` on its Play Store
     *  link. Null for any other referrer (Google's own `utm_source=…`, say). */
    fun codeFromReferrer(referrer: String?): String? =
        referrer?.split('&')
            ?.map { it.split('=', limit = 2) }
            ?.firstOrNull { it.size == 2 && it[0] == "code" }
            ?.let { normalize(java.net.URLDecoder.decode(it[1], "UTF-8")) }
}
