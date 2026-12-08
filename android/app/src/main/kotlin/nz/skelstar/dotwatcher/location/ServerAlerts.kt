package nz.skelstar.dotwatcher.location

import android.Manifest
import android.annotation.SuppressLint
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.MainActivity
import nz.skelstar.dotwatcher.R
import nz.skelstar.dotwatcher.data.DotWatcherRepository
import nz.skelstar.dotwatcher.network.ServerAlert
import java.util.concurrent.atomic.AtomicBoolean

/** The account feature that says the server sends notifications. */
const val SERVER_ALERTS_FEATURE = "server-alerts"

/** The "Groups near you" switch in Settings: a notification when you're out on Go and reach a group you can join.
 *  On by default. Plain SharedPreferences: not sensitive. */
object GroupsNearbySettings {
    private const val PREFS_NAME = "groups_nearby_alerts"
    private const val KEY_ENABLED = "enabled"

    fun isEnabled(context: Context): Boolean =
        context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE).getBoolean(KEY_ENABLED, true)

    fun setEnabled(context: Context, enabled: Boolean) {
        context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit().putBoolean(KEY_ENABLED, enabled).apply()
    }
}

/**
 * Server notifications on this phone (see .ai/plans/server-notifications.md). A reply the phone already gets (the
 * Go post, `GET /casual/live`, `GET /me`) carries `alerts`, the number waiting; this takes them from the server and
 * shows each one, tagged with the alert's id so it can't show twice. No push service. The phone's own switches
 * decide which kinds are shown: the server sends them all. Same rules as iOS's `ServerAlerts`.
 *
 * One per process: the tracking service and the app's ViewModel each [attach] their context.
 */
object ServerAlerts {
    private const val CHANNEL_ID = "server_alerts"
    private const val NOTIFICATION_ID = 3

    /** On the intent a tap opens: the alert's `tap` ("go_map", "group:{id}", "join:{id}"). */
    const val EXTRA_TAP = "server_alert_tap"
    /** On the intent a tap opens: the alert's id, to report the tap. */
    const val EXTRA_ALERT_ID = "server_alert_id"

    @SuppressLint("StaticFieldLeak") // The application context only.
    @Volatile private var context: Context? = null
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val isTaking = AtomicBoolean(false)

    fun attach(context: Context) {
        this.context = context.applicationContext
    }

    /** A reply said [count] alerts are waiting. Takes them unless that's already happening. */
    fun handle(repository: DotWatcherRepository, count: Int?) {
        val context = context ?: return
        if (count == null || count <= 0 || !isTaking.compareAndSet(false, true)) return
        scope.launch {
            try {
                val alerts = runCatching { repository.takeAlerts() }.getOrNull()
                    ?.takeIf { it.isSuccessful }?.body()?.alerts.orEmpty()
                for (alert in alerts) {
                    if (!wants(context, alert.kind)) continue
                    if (show(context, alert)) report(repository, alert.id, "shown")
                }
            } finally {
                isTaking.set(false)
            }
        }
    }

    /** Tells the server the alert was shown or tapped. Best effort: a failure changes nothing on the phone. */
    fun report(repository: DotWatcherRepository, id: String, seen: String) {
        scope.launch { runCatching { repository.reportAlert(id, seen) } }
    }

    /** The phone's switches: Crew alerts for `crew_joined`, Groups near you for `group_nearby`. Everything else,
     *  including `group_joined` (which the organiser chose for that group), is shown. */
    private fun wants(context: Context, kind: String): Boolean = when (kind) {
        "crew_joined" -> CrewAlertSettings.isEnabled(context)
        "group_nearby" -> GroupsNearbySettings.isEnabled(context)
        else -> true
    }

    /** False when notifications aren't allowed, so nothing was shown. */
    private fun show(context: Context, alert: ServerAlert): Boolean {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) return false

        context.getSystemService(NotificationManager::class.java)?.createNotificationChannel(
            NotificationChannel(CHANNEL_ID, "Notifications", NotificationManager.IMPORTANCE_DEFAULT).apply {
                description = "Crew who start tracking, people joining your group, and groups near you."
            }
        )
        val intent = Intent(context, MainActivity::class.java)
            .putExtra(EXTRA_ALERT_ID, alert.id)
            .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP)
        alert.tap?.let { intent.putExtra(EXTRA_TAP, it) }
        val open = PendingIntent.getActivity(
            context,
            // One request code per alert, so each keeps its own extras.
            alert.id.hashCode(),
            intent,
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val notification = NotificationCompat.Builder(context, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_stat_dot)
            .setContentTitle(alert.title)
            .setContentText(alert.body)
            .setAutoCancel(true)
            .setContentIntent(open)
            .build()
        NotificationManagerCompat.from(context).notify("server-${alert.id}", NOTIFICATION_ID, notification)
        return true
    }
}
