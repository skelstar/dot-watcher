package nz.skelstar.dotwatcher.ui.casual

import android.content.Context
import android.content.Intent
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.WifiTethering
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import java.time.Duration
import java.time.Instant
import kotlinx.coroutines.delay
import nz.skelstar.dotwatcher.network.SessionMembership

// A guest's Go map (.ai/plans/scan-and-run.md, step 4): the race's watch link to share, and when their last position
// was sent. Matches iOS's ShareRaceSheet and LastSentChip in CasualViews.swift.

/** The race's watch link, opened on this entrant's number (`?follow=214`, for the web page to pick up). A race's join
 *  code can't watch, so it uses the watch code; any other group is watched by its invite code. */
fun raceWatchUrl(race: SessionMembership, webBaseUrl: String): String {
    val base = "${webBaseUrl.trimEnd('/')}/code/${race.watchCode ?: race.inviteCode}"
    val number = race.raceNumber?.takeIf { it.isNotBlank() } ?: return base
    return "$base?follow=$number"
}

/** "Share the race": the watch link for family, saying it shows the whole race, not only this runner. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ShareRaceSheet(race: SessionMembership?, webBaseUrl: String, onDismiss: () -> Unit) {
    val context = LocalContext.current

    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .navigationBarsPadding()
                .padding(start = 20.dp, end = 20.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp),
        ) {
            Text("Share the race", style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
            if (race == null) {
                Text(
                    "You're not in a race right now.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            } else {
                RaceLinkButtons(race, webBaseUrl, context)
            }
        }
    }
}

@Composable
private fun RaceLinkButtons(race: SessionMembership, webBaseUrl: String, context: Context) {
    Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
        val url = raceWatchUrl(race, webBaseUrl)
        val you = race.raceNumber?.let { " You're number $it." }.orEmpty()
        Text(
            text = "Send this to family and friends. It shows the whole of ${race.sessionName} live on a web map, " +
                "every runner, not only you.$you No app and no account needed.",
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        Button(
            onClick = { context.shareRace(race, url) },
            colors = ButtonDefaults.buttonColors(containerColor = GoGreen),
            modifier = Modifier.fillMaxWidth(),
        ) { Text("Share link", fontWeight = FontWeight.Bold) }
        OutlinedButton(onClick = { context.openInBrowser(url) }, modifier = Modifier.fillMaxWidth()) {
            Text("Open in browser")
        }
        OutlinedButton(onClick = { context.copyToClipboard(url) }, modifier = Modifier.fillMaxWidth()) {
            Text("Copy link")
        }
    }
}

private fun Context.shareRace(race: SessionMembership, url: String) {
    val number = race.raceNumber?.let { " I'm number $it." }.orEmpty()
    val send = Intent(Intent.ACTION_SEND).apply {
        type = "text/plain"
        putExtra(Intent.EXTRA_TEXT, "Follow ${race.sessionName} live.$number This link shows the whole race. $url")
    }
    startActivity(Intent.createChooser(send, "Share the race"))
}

/** A guest's chip on the Go map: when their last position reached the server. */
@Composable
fun LastSentChip(lastSentAt: Instant?, modifier: Modifier = Modifier) {
    var now by remember { mutableStateOf(Instant.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            delay(5_000)
            now = Instant.now()
        }
    }
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp),
        modifier = modifier
            .height(40.dp)
            .shadow(2.dp, CircleShape)
            .background(Color.White.copy(alpha = 0.92f), CircleShape)
            .padding(horizontal = 12.dp),
    ) {
        Icon(Icons.Outlined.WifiTethering, contentDescription = null, tint = Color.Black, modifier = Modifier.size(18.dp))
        Text(lastSentText(lastSentAt, now), color = Color.Black, fontWeight = FontWeight.SemiBold)
    }
}

/** "Sent just now", "Sent 25 s ago", "Sent 3 min ago", or "Not sent yet". */
internal fun lastSentText(lastSentAt: Instant?, now: Instant): String {
    lastSentAt ?: return "Not sent yet"
    val seconds = Duration.between(lastSentAt, now).seconds.coerceAtLeast(0)
    return when {
        seconds < 10 -> "Sent just now"
        seconds < 60 -> "Sent $seconds s ago"
        else -> "Sent ${seconds / 60} min ago"
    }
}
