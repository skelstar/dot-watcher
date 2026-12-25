package nz.skelstar.dotwatcher

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.viewModels
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat
import nz.skelstar.dotwatcher.crew.CrewLink
import nz.skelstar.dotwatcher.groups.InstallReferrer
import nz.skelstar.dotwatcher.groups.JoinLink
import nz.skelstar.dotwatcher.location.CrewOutAlerts
import nz.skelstar.dotwatcher.location.ServerAlerts

/**
 * Android's location background-tracking permissions come in a strict sequence a single request
 * can't collapse: foreground location first, then (only once granted) background location as a
 * separate ask, per Android 10+'s policy — see .ai/plans/android-app.md's Milestone 2 notes. iOS
 * grants the CLLocationManager-equivalent of both in one prompt (README.md, "ios" section), so
 * this multi-step dance has no direct iOS analogue.
 */
class MainActivity : ComponentActivity() {
    private var hasBackgroundLocationPermission by mutableStateOf(false)

    // Activity-scoped, so this is the same instance the Compose tree gets from viewModel().
    private val appViewModel: AppViewModel by viewModels()

    private val requestForegroundLocation = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) { grants ->
        val foregroundGranted = grants[Manifest.permission.ACCESS_FINE_LOCATION] == true ||
            grants[Manifest.permission.ACCESS_COARSE_LOCATION] == true
        if (foregroundGranted) {
            requestBackgroundLocationIfNeeded()
        }
    }

    private val requestBackgroundLocation = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { granted ->
        hasBackgroundLocationPermission = granted
        if (granted) requestBatteryOptimizationExemptionIfNeeded()
    }

    private val requestNotificationPermission = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { /* Notification denial only affects whether the tracking notification is visible, not
          whether tracking itself works — nothing to gate on here. */ }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            requestNotificationPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
        }

        if (isForegroundLocationGranted()) {
            hasBackgroundLocationPermission = isBackgroundLocationGranted()
            if (!hasBackgroundLocationPermission) {
                requestBackgroundLocationIfNeeded()
            } else {
                requestBatteryOptimizationExemptionIfNeeded()
            }
        } else {
            requestForegroundLocation.launch(
                arrayOf(Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION)
            )
        }

        // On a rotation or other recreation the original intent is still attached, and replaying
        // it would pop the same "Add X to your crew?" confirmation again.
        if (savedInstanceState == null) {
            // A new install from a race's web page: the Play Store passes the group's code on, once.
            InstallReferrer.checkOnce(this) { code -> appViewModel.onJoinLink(code) }
            handleCrewLink(intent)
            handleCrewOutAlertTap(intent)
            handleServerAlertTap(intent)
        }

        setContent {
            DotWatcherApp(hasBackgroundLocationPermission = hasBackgroundLocationPermission)
        }
    }

    // The activity is singleTask, so a crew link opened while the app is already running arrives
    // here instead of starting a second copy of the app.
    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleCrewLink(intent)
        handleCrewOutAlertTap(intent)
        handleServerAlertTap(intent)
    }

    /** A tap on a server notification (see [ServerAlerts]): the Go map, a group's sheet, or a group's join sheet. */
    private fun handleServerAlertTap(intent: Intent?) {
        val id = intent?.getStringExtra(ServerAlerts.EXTRA_ALERT_ID) ?: return
        val tap = intent.getStringExtra(ServerAlerts.EXTRA_TAP)
        intent.removeExtra(ServerAlerts.EXTRA_ALERT_ID)
        intent.removeExtra(ServerAlerts.EXTRA_TAP)
        appViewModel.onServerAlertTap(tap, id)
    }

    /** A tap on a crew-out alert ("DW: Mia has joined"): the Go map, if the Go run is still going. */
    private fun handleCrewOutAlertTap(intent: Intent?) {
        if (intent?.getBooleanExtra(CrewOutAlerts.EXTRA_OPEN_GO_MAP, false) != true) return
        intent.removeExtra(CrewOutAlerts.EXTRA_OPEN_GO_MAP)
        appViewModel.openGoMapIfTracking()
    }

    /** An Android App Link: https://<web host>/crew/{CODE}, from a tap in a message or from the
     *  phone's camera app scanning a crew QR code. Only leads to the confirmation, never adds. */
    private fun handleCrewLink(intent: Intent?) {
        if (intent?.action != Intent.ACTION_VIEW) return
        CrewLink.codeFromUrl(intent.dataString)?.let { appViewModel.onCrewLink(it) }
        // A group's join link (.ai/plans/scan-and-run.md, step 5): opens its join sheet, never joins on its own.
        JoinLink.codeFromUrl(intent.dataString)?.let { appViewModel.onJoinLink(it) }
    }

    override fun onResume() {
        super.onResume()
        // The runner may have just changed location to "Allow all the time" in system settings
        // (the only place that option can be chosen) — pick it up so the consent screen replaces
        // the "allow all the time" explainer without a relaunch.
        hasBackgroundLocationPermission =
            isForegroundLocationGranted() && isBackgroundLocationGranted()
        // On launch and each return to the front: apply the saved start-screen palette, then fetch the server one for next time.
        appViewModel.refreshPalette()
    }

    // onStart and onStop, not onResume and onPause: a permission dialog hasn't put the app away.
    override fun onStart() {
        super.onStart()
        appViewModel.reportAppActivity("app_opened")
    }

    override fun onStop() {
        super.onStop()
        // A rotation stops and restarts the activity; the app hasn't gone anywhere.
        if (!isChangingConfigurations) appViewModel.reportAppActivity("app_backgrounded")
    }

    private fun requestBackgroundLocationIfNeeded() {
        if (isBackgroundLocationGranted()) {
            hasBackgroundLocationPermission = true
            requestBatteryOptimizationExemptionIfNeeded()
        } else if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            requestBackgroundLocation.launch(Manifest.permission.ACCESS_BACKGROUND_LOCATION)
        } else {
            // Below Android 10, foreground location grants background access too — no separate
            // permission exists.
            hasBackgroundLocationPermission = true
            requestBatteryOptimizationExemptionIfNeeded()
        }
    }

    /**
     * OEM battery optimization is the single biggest platform-parity risk versus iOS (see
     * .ai/plans/android-app.md) — this exemption prompt only removes the *stock* Android Doze/App
     * Standby restriction. Samsung/Xiaomi/etc.'s own "let this app run in background" toggles are
     * separate, vendor-specific settings screens this can't reach, and are left as a manual step
     * for the runner (worth surfacing in-app copy in a later milestone).
     */
    private fun requestBatteryOptimizationExemptionIfNeeded() {
        val powerManager = getSystemService(PowerManager::class.java) ?: return
        if (powerManager.isIgnoringBatteryOptimizations(packageName)) return

        val intent = Intent(
            Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS,
            Uri.parse("package:$packageName"),
        )
        // Some OEM/Play builds restrict this action and have nothing to resolve it, which would
        // otherwise throw ActivityNotFoundException — treat "can't ask" the same as "declined".
        if (intent.resolveActivity(packageManager) != null) {
            startActivity(intent)
        }
    }

    private fun isForegroundLocationGranted(): Boolean =
        ContextCompat.checkSelfPermission(this, Manifest.permission.ACCESS_FINE_LOCATION) ==
            PackageManager.PERMISSION_GRANTED ||
            ContextCompat.checkSelfPermission(this, Manifest.permission.ACCESS_COARSE_LOCATION) ==
            PackageManager.PERMISSION_GRANTED

    private fun isBackgroundLocationGranted(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.Q ||
            ContextCompat.checkSelfPermission(this, Manifest.permission.ACCESS_BACKGROUND_LOCATION) ==
            PackageManager.PERMISSION_GRANTED
}
