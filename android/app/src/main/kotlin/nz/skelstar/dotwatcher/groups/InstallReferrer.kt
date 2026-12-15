package nz.skelstar.dotwatcher.groups

import android.content.Context
import com.android.installreferrer.api.InstallReferrerClient
import com.android.installreferrer.api.InstallReferrerStateListener

/**
 * A new install's group code, from the Play Store (.ai/plans/scan-and-run.md, step 5): the race's web page links to
 * the Play Store with `referrer=code%3DRIDGE7`, and the app reads it once, on its first launch, so the person doesn't
 * scan the poster again. Asked once per install whatever the answer; most installs have no code.
 */
object InstallReferrer {
    private const val PREFS = "install_referrer"
    private const val KEY_ASKED = "asked"

    fun checkOnce(context: Context, onCode: (String) -> Unit) {
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        if (prefs.getBoolean(KEY_ASKED, false)) return
        val client = InstallReferrerClient.newBuilder(context.applicationContext).build()
        runCatching {
            client.startConnection(object : InstallReferrerStateListener {
                override fun onInstallReferrerSetupFinished(responseCode: Int) {
                    if (responseCode == InstallReferrerClient.InstallReferrerResponse.OK) {
                        runCatching { client.installReferrer.installReferrer }.getOrNull()
                            ?.let(JoinLink::codeFromReferrer)
                            ?.let(onCode)
                    }
                    // Not available (an emulator without the Play Store, a sideloaded build): don't ask again either.
                    if (responseCode != InstallReferrerClient.InstallReferrerResponse.SERVICE_UNAVAILABLE) {
                        prefs.edit().putBoolean(KEY_ASKED, true).apply()
                    }
                    runCatching { client.endConnection() }
                }

                override fun onInstallReferrerServiceDisconnected() = Unit
            })
        }
    }
}
