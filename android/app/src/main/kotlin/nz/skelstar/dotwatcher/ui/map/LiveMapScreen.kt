package nz.skelstar.dotwatcher.ui.map

import android.content.Context
import android.content.Intent
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.width
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shadow
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.vector.PathParser
import androidx.core.net.toUri
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withContext
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.BuildConfig
import nz.skelstar.dotwatcher.crew.CrewModel
import nz.skelstar.dotwatcher.data.DotWatcherRepository
import nz.skelstar.dotwatcher.location.LocationTrackingService
import nz.skelstar.dotwatcher.location.POST_INTERVAL_SECONDS
import nz.skelstar.dotwatcher.location.TrackingState
import nz.skelstar.dotwatcher.nearby.NearbyOrganiser
import nz.skelstar.dotwatcher.network.MapMessagePin
import nz.skelstar.dotwatcher.network.RunnerPosition
import nz.skelstar.dotwatcher.network.SessionMembership
import nz.skelstar.dotwatcher.network.errorMessageOrStatus
import nz.skelstar.dotwatcher.network.networkMessage
import nz.skelstar.dotwatcher.route.GpxRoute
import nz.skelstar.dotwatcher.route.isDrawable
import nz.skelstar.dotwatcher.route.parseGpx
import nz.skelstar.dotwatcher.ui.casual.StopPill
import nz.skelstar.dotwatcher.ui.crew.CrewFlow
import nz.skelstar.dotwatcher.ui.crew.CrewStage
import nz.skelstar.dotwatcher.ui.groups.MapCrosshair
import nz.skelstar.dotwatcher.ui.nearby.NearbyOrganiserSheet
import nz.skelstar.dotwatcher.ui.theme.UiFontFamily
import java.time.Duration
import java.util.Locale
import java.time.Instant

/** How often the map polls for other runners' positions, matching the web client's cadence
 *  (repo root README.md, "client" section). This is the read side only; posting this device's
 *  own position is [LocationTrackingService]'s job (Milestone 2), independent of this screen's
 *  lifecycle so it survives the screen being locked or the app being backgrounded. */
private const val POLL_INTERVAL_MS = 10_000L
private const val PIN_POLL_INTERVAL_MS = 15_000L

/**
 * Hosts the live map for [membership]'s session, laid out per the "In-Session Map Redesign v2"
 * artifact: the map fills the screen with floating controls over it — wordmark and auto-stop
 * countdown top-left, a right rail (share, invite code), the people in the session as dots bottom-left
 * and a hold-to-stop pill bottom-right, which stops sharing and leaves the session. The map is shown while
 * sharing, and behind the "share your location?" sheet just before; when sharing ends by itself (the chosen
 * time runs out) the session is left too. Polls everyone's latest positions to feed [MapScreen] and
 * surfaces [LocationTrackingService]'s state without owning the tracking loop itself.
 */
@Composable
fun LiveMapScreen(
    membership: SessionMembership,
    repository: DotWatcherRepository,
    crew: CrewModel,
    onLeaveSession: () -> Unit,
    /** The nearby controls for the organiser of a session made nearby; null for everyone else. */
    nearbyOrganiser: NearbyOrganiser? = null,
) {
    val context = LocalContext.current
    var positions by remember { mutableStateOf<List<RunnerPosition>>(emptyList()) }
    var showNearby by remember { mutableStateOf(false) }
    var showPeople by remember { mutableStateOf(false) }
    var showInviteCode by remember { mutableStateOf(false) }
    var showExtendSheet by remember { mutableStateOf(false) }
    var crewStage by remember { mutableStateOf(CrewStage.None) }
    // Fit-all is lit by default; following a runner or panning away turns it off.
    var fitAll by remember { mutableStateOf(true) }
    var followedRunner by remember { mutableStateOf<String?>(null) }
    var fitAllTick by remember { mutableStateOf(0) }
    val follow: (String) -> Unit = { name ->
        if (name == followedRunner) {
            // Tapping the runner you're following lets go again.
            followedRunner = null
            fitAll = true
            fitAllTick++
        } else {
            followedRunner = name
            fitAll = false
        }
    }
    val trackingState by LocationTrackingService.state.collectAsState()
    val pausedForBattery = (trackingState as? TrackingState.Tracking)?.pausedForBattery == true

    // Blocking needs user ids, which only the session's runner list has (positions carry names). Loaded
    // when the people list opens or a block is asked for, so a block made from either is current.
    var runnerIds by remember { mutableStateOf<Map<String, String>>(emptyMap()) }
    var blockCandidate by remember { mutableStateOf<String?>(null) }
    var blockError by remember { mutableStateOf<String?>(null) }
    val crewState by crew.state.collectAsState()
    val scope = rememberCoroutineScope()
    LaunchedEffect(showPeople, blockCandidate) {
        if (!showPeople && blockCandidate == null) return@LaunchedEffect
        runCatching { repository.getSessionRunners(membership.sessionId) }
            .getOrNull()?.takeIf { it.isSuccessful }?.body()?.let { runners ->
                runnerIds = runners.associate { it.displayName to it.userId }
            }
    }
    fun blockParticipant(name: String) {
        val userId = runnerIds[name]
        if (userId == null) {
            blockError = "Couldn't find that participant. Try opening the list again and blocking again."
            return
        }
        scope.launch {
            val result = runCatching { repository.blockUser(userId) }
            val response = result.getOrNull()
            when {
                // The server has already ended their membership: drop them from the map without waiting for a poll.
                response?.isSuccessful == true -> {
                    positions = positions.filterNot { it.runnerName == name }
                    runnerIds = runnerIds - name
                    // The server also ends any crew link with them, so reload rather than show a stale crew.
                    crew.refresh()
                }
                response != null -> blockError = response.errorMessageOrStatus()
                else -> blockError = result.exceptionOrNull()?.networkMessage() ?: "Network error."
            }
        }
    }

    // Sharing ending by itself (the chosen time ran out) ends the session too, as stopping does. Only after
    // sharing has been seen running, since the service takes a moment to start; and not when the runner
    // already chose to leave, which stops the service on its way out.
    var wasSharing by remember { mutableStateOf(false) }
    var leaving by remember { mutableStateOf(false) }
    val leaveNow = {
        leaving = true
        onLeaveSession()
    }
    LaunchedEffect(trackingState) {
        if (trackingState is TrackingState.Tracking) {
            wasSharing = true
        } else if (wasSharing && !leaving) {
            leaving = true
            onLeaveSession()
        }
    }

    // Polls everyone's latest positions, including this device's own once the server has it.
    // Only while the app is visible (STARTED): with the screen locked or the app backgrounded
    // nobody is looking at the map, so the radio and CPU are left alone — the foreground service
    // keeps sending this device's own position regardless. Resuming restarts the loop, which
    // fetches immediately.
    val lifecycleOwner = LocalLifecycleOwner.current
    LaunchedEffect(membership.sessionId, lifecycleOwner) {
        lifecycleOwner.lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (isActive) {
                runCatching { repository.getLatestPositions(membership.sessionId) }
                    .onSuccess { response ->
                        response.body()?.let { groups ->
                            positions = groups.mapNotNull { it.firstOrNull() }
                        }
                    }
                delay(POLL_INTERVAL_MS)
            }
        }
    }

    // Message pins: everyone in the session sees them, runners drop them. None without the feature. They don't
    // come with position reads, so they have their own slower poll.
    val hasMapPins = repository.hasFeature(MAP_PINS_FEATURE)
    var messagePins by remember(membership.sessionId) { mutableStateOf<List<MapMessagePin>>(emptyList()) }
    var pendingPin by remember { mutableStateOf<PendingPin?>(null) }
    // Which pins' message cards are open (and where they were moved to) is kept on the phone: PinCards.
    var pinToDelete by remember { mutableStateOf<MapMessagePin?>(null) }
    var mapCentre by remember { mutableStateOf<Pair<Double, Double>?>(null) }
    val canDropPin = hasMapPins && membership.role == "runner" && trackingState is TrackingState.Tracking
    LaunchedEffect(membership.sessionId, lifecycleOwner, hasMapPins) {
        if (!hasMapPins) return@LaunchedEffect
        lifecycleOwner.lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (isActive) {
                // A failure keeps the pins already shown.
                runCatching { repository.getSessionPins(membership.sessionId) }
                    .getOrNull()?.body()?.let { messagePins = it }
                delay(PIN_POLL_INTERVAL_MS)
            }
        }
    }

    pendingPin?.let { spot ->
        DropPinSheet(
            audience = "Everyone in this session will see it.",
            pinsLeft = pinsLeft(if (membership.isOwner) ORGANISER_PIN_ALLOWANCE else MEMBER_PIN_ALLOWANCE, messagePins),
            onDrop = { message ->
                pinRequest({
                    repository.createSessionPin(membership.sessionId, spot.latitude, spot.longitude, message)
                }) { pin ->
                    if (pin != null) messagePins = messagePins.filterNot { it.id == pin.id } + pin
                }
            },
            onDismiss = { pendingPin = null },
        )
    }

    pinToDelete?.let { pin ->
        DeletePinDialog(
            onDelete = {
                pinRequest({ repository.deleteSessionPin(membership.sessionId, pin.id) }) {
                    messagePins = messagePins.filterNot { it.id == pin.id }
                    PinCards.forget(context, pin.id)
                }
            },
            onDismiss = { pinToDelete = null },
        )
    }

    // The session's one GPX route, shared by everyone in it. Loaded when the session changes and each
    // time the app comes back to the front, so a route someone else added shows up then.
    val noRoute = GpxRoute(emptyList(), emptyList())
    var gpxRoute by remember(membership.inviteCode) { mutableStateOf(noRoute) }
    val route = gpxRoute.points
    var routeFocusTick by remember { mutableStateOf(0) }
    suspend fun loadRoute() {
        val response = runCatching { repository.getSessionRoute(membership.inviteCode) }.getOrNull() ?: return
        when {
            response.code() == 404 -> gpxRoute = noRoute
            response.isSuccessful -> {
                val bytes = runCatching { response.body()?.bytes() }.getOrNull() ?: return
                gpxRoute = withContext(Dispatchers.Default) { parseGpx(bytes) }
            }
            // Anything else keeps whatever route is already shown.
        }
    }
    LaunchedEffect(membership.inviteCode, lifecycleOwner) {
        lifecycleOwner.lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) { loadRoute() }
    }
    val routeActions = RouteActions(
        hasRoute = route.isDrawable(),
        audience = "Everyone in the group sees this route.",
        removeMessage = "This removes the route for everyone in the session.",
        upload = { gpx ->
            val result = runCatching { repository.uploadSessionRoute(membership.sessionId, gpx) }
            val response = result.getOrNull()
            when {
                response == null -> result.exceptionOrNull()?.networkMessage() ?: "Network error. Try again."
                !response.isSuccessful -> response.errorMessageOrStatus()
                else -> {
                    loadRoute()
                    null
                }
            }
        },
        remove = {
            val result = runCatching { repository.deleteSessionRoute(membership.sessionId) }
            val response = result.getOrNull()
            when {
                response == null -> result.exceptionOrNull()?.networkMessage() ?: "Network error. Try again."
                // 404: nothing to remove, the same end state.
                response.isSuccessful || response.code() == 404 -> {
                    gpxRoute = noRoute
                    null
                }
                else -> response.errorMessageOrStatus()
            }
        },
    )

    (trackingState as? TrackingState.Tracking)?.takeIf { showExtendSheet }?.let { tracking ->
        ExtendSessionSheet(
            expiresAt = tracking.expiresAt,
            onExtend = { LocationTrackingService.extend(context, it) },
            onStopNow = {
                showExtendSheet = false
                leaveNow()
            },
            onDismiss = { showExtendSheet = false },
        )
    }

    if (showPeople) {
        MapPeopleSheet(
            title = "In this session",
            names = sessionNames(membership.displayName, positions),
            me = membership.displayName,
            positions = positions,
            followed = followedRunner,
            onSelect = { name ->
                showPeople = false
                follow(name)
            },
            onDismiss = { showPeople = false },
            onBlock = { name ->
                showPeople = false
                blockCandidate = name
            },
        )
    }

    blockCandidate?.let { name ->
        val userId = runnerIds[name]
        val inCrew = userId?.let { id -> crewState.members.any { it.userId == id } } == true
        BlockOrReportDialog(
            name = name,
            userId = userId,
            place = "the session \"${membership.sessionName}\" (${membership.inviteCode})",
            blockMessage = "They'll be removed from this session and won't be able to join any of your sessions again." +
                if (inCrew) " They'll also be removed from your crew." else "",
            onBlock = { blockParticipant(name) },
            onDismiss = { blockCandidate = null },
        )
    }

    blockError?.let { message ->
        AlertDialog(
            onDismissRequest = { blockError = null },
            title = { Text("Couldn't block user") },
            text = { Text(message) },
            confirmButton = { TextButton(onClick = { blockError = null }) { Text("OK") } },
        )
    }

    if (showNearby && nearbyOrganiser != null) {
        NearbyOrganiserSheet(organiser = nearbyOrganiser, onDismiss = { showNearby = false })
    }

    // The session map has no crew chip (bottom left is the runners), so its Crew button opens the sheet.
    CrewFlow(crew = crew, state = crewState, stage = crewStage, onStage = { crewStage = it })

    if (showInviteCode) {
        InviteCodeDialog(
            code = membership.inviteCode,
            onShare = { context.shareInviteLink(membership) },
            onDismiss = { showInviteCode = false },
        )
    }

    Box(modifier = Modifier.fillMaxSize()) {
        MapScreen(
            positions = positions,
            linzApiKey = BuildConfig.LINZ_API_KEY,
            currentUserName = membership.displayName,
            followedRunner = followedRunner,
            fitAll = fitAll,
            fitAllTick = fitAllTick,
            sendIntervalSeconds = POST_INTERVAL_SECONDS,
            ownPaused = pausedForBattery,
            routes = listOf(route),
            waypoints = if (route.isDrawable()) gpxRoute.waypoints else emptyList(),
            routeFocus = route,
            routeFocusTick = routeFocusTick,
            joinRange = nearbyOrganiser
                ?.takeIf { it.status.nearby }
                ?.meetingPoint
                ?.let { JoinRange(it.latitude, it.longitude, nearbyOrganiser.status.radiusMeters) },
            onCenterChanged = { latitude, longitude -> mapCentre = latitude to longitude },
            messagePins = messagePins,
            onMessagePinTapped = { id -> PinCards.toggle(context, id) },
            openPinIds = PinCards.openIds(context),
            onPinCardTapped = { id -> PinCards.close(context, id) },
            onDeletePinTapped = { pinToDelete = it },
            onLongPress = if (canDropPin) {
                { latitude, longitude -> pendingPin = PendingPin(latitude, longitude) }
            } else {
                null
            },
            onRunnerTapped = { name ->
                // Tapping the runner you're following lets go again.
                followedRunner = if (name == followedRunner) null else name
                fitAll = false
            },
            onUserMovedCamera = {
                followedRunner = null
                fitAll = false
            },
        )

        // The crosshair marks where the pin button drops; not needed while the centre is on your own dot.
        if (canDropPin && followedRunner == null && !(fitAll && positions.size <= 1)) {
            MapCrosshair(modifier = Modifier.align(Alignment.Center))
        }

        // Top-left: the wordmark, which becomes the auto-stop timer pill while this device is sharing.
        Box(
            modifier = Modifier
                .align(Alignment.TopStart)
                .statusBarsPadding()
                .padding(start = 14.dp, top = 8.dp),
        ) {
            val tracking = trackingState as? TrackingState.Tracking
            if (tracking != null) {
                WordmarkTimerPill(membership.displayName.initials(), tracking) { showExtendSheet = true }
            } else {
                Wordmark(initials = membership.displayName.initials())
            }
        }

        // Right rail: share, fit all, web map, invite code, and an overflow menu holding Leave.
        Column(
            modifier = Modifier
                .align(Alignment.TopEnd)
                .statusBarsPadding()
                .padding(end = 14.dp, top = 8.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            RailButton(RailIcon.Share, "Share invite link") { context.shareInviteLink(membership) }
            RailButton(RailIcon.Fit, "Fit all runners", active = fitAll) {
                followedRunner = null
                fitAll = true
                fitAllTick++
            }
            if (crewState.isAvailable) {
                RailButton(RailIcon.Crew, "Crew") { crewStage = CrewStage.List }
            }
            RailButton(RailIcon.Globe, "Open web map") { context.openWebMap(membership) }
            RailButton(RailIcon.Hash, "Invite code") { showInviteCode = true }
            // Drops a pin at the map's centre; press and hold on the map drops one there.
            if (canDropPin) {
                RailButton(RailIcon.MessagePin, "Drop a pin here") {
                    mapCentre?.let { (latitude, longitude) -> pendingPin = PendingPin(latitude, longitude) }
                }
            }
            // Everyone sees the group's route; only its organiser adds, replaces or removes it.
            if (membership.isOwner) {
                RouteRailButton(routeActions) {
                    // Show the new route whole, and stop fitting so the next poll doesn't pull away from it.
                    followedRunner = null
                    fitAll = false
                    routeFocusTick++
                }
            }
            if (nearbyOrganiser != null) {
                RailButton(RailIcon.Pin, "Nearby join") { showNearby = true }
            }
        }

        // While paused for battery, the card below carries its own Stop and takes the bottom edge. Nothing
        // to stop until sharing has started: the map is also the backdrop for the "share your location?" sheet.
        if (!pausedForBattery) {
            MapPeopleChip(
                names = sessionNames(membership.displayName, positions),
                me = membership.displayName,
                positions = positions,
                followed = followedRunner,
                countLabel = "${sessionNames(membership.displayName, positions).size} people in this session",
                onFollow = follow,
                onShowAll = { showPeople = true },
                onBlock = { blockCandidate = it },
                modifier = Modifier
                    .align(Alignment.BottomStart)
                    .navigationBarsPadding()
                    .padding(start = 14.dp, bottom = 26.dp),
            )
            if (trackingState is TrackingState.Tracking) {
                StopPill(
                    onStop = leaveNow,
                    modifier = Modifier
                        .align(Alignment.BottomEnd)
                        .navigationBarsPadding()
                        .padding(end = 14.dp, bottom = 26.dp),
                )
            }
        }

        val lastError = (trackingState as? TrackingState.Tracking)?.lastError
        if (pausedForBattery) {
            BatteryPausedCard(
                lastError = lastError,
                onSendNow = { LocationTrackingService.sendNow(context) },
                onAuto = { LocationTrackingService.resumeAutomatic(context) },
                onStop = leaveNow,
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .navigationBarsPadding()
                    .padding(start = 12.dp, end = 12.dp, bottom = 16.dp),
            )
        } else if (lastError != null) {
            Text(
                text = "Couldn't send your position: $lastError",
                color = MaterialTheme.colorScheme.error,
                modifier = Modifier
                    .align(Alignment.BottomStart)
                    .navigationBarsPadding()
                    .padding(start = 16.dp, end = 16.dp, bottom = 84.dp),
            )
        }
    }
}

internal val GlassColor = Color.White.copy(alpha = 0.82f)
internal val StopRed = Color(0xFFFF3B30)
internal val AccentBlue = Color(0xFF0A84FF)

internal fun String.initials(): String = initialsFor(this)

/** The dot-watchr wordmark with the runner's initials as the "o", drawn straight on the map. */
@Composable
internal fun Wordmark(initials: String, halo: Boolean = true) {
    val shadow = if (halo) Shadow(color = Color.White, blurRadius = 8f) else null
    val textStyle = TextStyle(
        fontFamily = UiFontFamily,
        color = Color.Black,
        fontSize = 19.sp,
        fontWeight = FontWeight.ExtraBold,
        letterSpacing = (-0.6).sp,
        shadow = shadow,
    )
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("d", style = textStyle)
        Box(
            modifier = Modifier.padding(horizontal = 1.dp).size(25.dp).clip(CircleShape).background(AccentBlue),
            contentAlignment = Alignment.Center,
        ) {
            Text(initials, color = Color.White, fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
        }
        Text("t-watchr", style = textStyle)
    }
}

/** How long before the auto-stop the timer bar turns red. */
private val RED_ZONE = Duration.ofMinutes(5)

/** The wordmark in a frosted chip that doubles as the auto-stop timer, like a fuel gauge on its
 *  side: a solid bar (remaining ÷ the session's total, original choice plus extensions) fills the
 *  pill at the start and drains right to left, with the time left at the right end. Your latitude and
 *  longitude sit under it. The bar turns red for the last [RED_ZONE]. Tap to extend. */
@Composable
internal fun WordmarkTimerPill(initials: String, tracking: TrackingState.Tracking, onClick: () -> Unit) {
    val now by rememberSecondClock()
    val total = tracking.totalDuration.coerceAtLeast(Duration.ofSeconds(1))
    val remaining = Duration.between(now, tracking.expiresAt).coerceAtLeast(Duration.ZERO)
    val fraction = (remaining.seconds.toFloat() / total.seconds.toFloat()).coerceIn(0f, 1f)
    val barColor = if (remaining <= RED_ZONE) Color(0xFFE5372D) else Color.White.copy(alpha = 0.9f)

    val coordinate by LocationTrackingService.coordinate.collectAsState()
    val coordinates = coordinateLabel(coordinate)

    Box(
        // The same corners as the "‹ Home" and group chips under it.
        modifier = Modifier.width(204.dp).height(58.dp).clip(RoundedCornerShape(14.dp))
            .background(Color.White.copy(alpha = 0.3f))
            .clickable(onClick = onClick)
            .semantics {
                contentDescription = "Auto-stops in ${(remaining.seconds + 59) / 60} minutes"
                stateDescription = coordinates
            },
    ) {
        Box(Modifier.fillMaxHeight().fillMaxWidth(fraction).background(barColor))
        Column(
            modifier = Modifier.fillMaxSize().padding(horizontal = 14.dp),
            verticalArrangement = Arrangement.Center,
            horizontalAlignment = Alignment.End,
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Wordmark(initials = initials, halo = false)
                Spacer(Modifier.weight(1f))
                Text(
                    text = timeLeftLabel(remaining),
                    color = Color.Black,
                    fontSize = 13.sp,
                    fontWeight = FontWeight.Bold,
                    style = TextStyle(fontFamily = UiFontFamily, fontFeatureSettings = "tnum"),
                )
            }
            // Empty until the first fix; the chip's height is fixed, so nothing moves when it arrives.
            Text(
                text = coordinates,
                color = Color.Black,
                fontSize = 11.sp,
                fontWeight = FontWeight.Medium,
                fontFamily = FontFamily.Monospace,
                maxLines = 1,
            )
        }
    }
}

/** "-41.29440, 174.76560" (latitude first, to about a metre), or "" with no fix yet. */
internal fun coordinateLabel(coordinate: Pair<Double, Double>?): String =
    coordinate?.let { (latitude, longitude) -> String.format(Locale.US, "%.5f, %.5f", latitude, longitude) }.orEmpty()

/** "1h 20m" from an hour up, "29m" under it, whole seconds ("35s") in the last minute. */
internal fun timeLeftLabel(remaining: Duration): String {
    if (remaining.seconds < 60) return "${remaining.seconds + if (remaining.nano > 0) 1 else 0}s"
    val minutes = (remaining.seconds + 59) / 60
    return if (minutes >= 60) "${minutes / 60}h ${minutes % 60}m" else "${minutes}m"
}

/** Rail glyphs: the 24×24 stroke paths from the redesign mock, so they match it exactly. */
internal enum class RailIcon(val paths: List<String>) {
    Share(listOf("M12 15V3M8 7l4-4 4 4M6 11H5a1 1 0 0 0-1 1v8a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-8a1 1 0 0 0-1-1h-1")),
    Fit(listOf("M4 9V5a1 1 0 0 1 1-1h4M15 4h4a1 1 0 0 1 1 1v4M20 15v4a1 1 0 0 1-1 1h-4M9 20H5a1 1 0 0 1-1-1v-4")),
    Globe(listOf("M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18")),
    Hash(listOf("M5 9h14M5 15h14M10 4L8 20M16 4l-2 16")),
    Pin(listOf("M12 21s-6-5.2-6-10a6 6 0 0 1 12 0c0 4.8-6 10-6 10zM12 8.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5")),
    /** A drawing pin, for dropping a message pin ([Pin] is the map marker shape). */
    MessagePin(listOf("M8 3h8M9.5 3v6L6 13v2h12v-2l-3.5-4V3M12 15v6")),
    More(listOf("M5 12h.01M12 12h.01M19 12h.01")),
    /** Two people, for the crew sheet. */
    Crew(listOf(
        "M9 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM2.5 20c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6",
        "M16 4.3a3.5 3.5 0 0 1 0 6.4M18 14.2c2.1.6 3.5 2.6 3.5 5.8",
    )),
    Eye(listOf("M2 12s3.6-6.5 10-6.5S22 12 22 12s-3.6 6.5-10 6.5S2 12 2 12zM12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6")),
    Settings(listOf(
        "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z",
        "M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z",
    )),
    Battery(listOf("M4 7h13a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2zM22 11v2M6 10v4")),
    /** A start point, a finish point and the winding path between (iOS uses the SF Symbol
     *  point.topleft.down.to.point.bottomright.curvepath). */
    Route(listOf(
        "M6 3.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5M18 15.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5",
        "M6 8.5v1.5a3 3 0 0 0 3 3h6a3 2.5 0 0 1 3 2.5",
    )),
}

/** Placeholder durations from the redesign mock — to be confirmed. */
private val EXTEND_OPTIONS = listOf(
    "+30 min" to Duration.ofMinutes(30),
    "+1 hr" to Duration.ofHours(1),
    "+2 hr" to Duration.ofHours(2),
)

/** Opened by tapping the countdown: add time to the current auto-stop (the sheet stays open and
 *  its "Auto-stops in" line updates), or stop now. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun ExtendSessionSheet(
    expiresAt: Instant,
    onExtend: (Duration) -> Unit,
    onStopNow: () -> Unit,
    onDismiss: () -> Unit,
) {
    val now by rememberSecondClock()
    val remaining = Duration.between(now, expiresAt).coerceAtLeast(Duration.ZERO)
    val label = if (remaining.toHours() >= 1) {
        "Auto-stops in ${remaining.toHours()} hr ${remaining.toMinutes() % 60} min"
    } else {
        "Auto-stops in ${(remaining.seconds + 59) / 60} min"
    }
    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier.padding(start = 18.dp, end = 18.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Text(label, style = MaterialTheme.typography.labelLarge)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                EXTEND_OPTIONS.forEach { (text, duration) ->
                    OutlinedButton(onClick = { onExtend(duration) }, modifier = Modifier.weight(1f)) {
                        Text(text)
                    }
                }
            }
            Row(
                modifier = Modifier.fillMaxWidth().height(44.dp).clip(RoundedCornerShape(22.dp))
                    .background(StopRed).clickable(onClick = onStopNow),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.Center,
            ) {
                Box(Modifier.size(10.dp).clip(RoundedCornerShape(3.dp)).background(Color.White))
                Spacer(Modifier.width(8.dp))
                Text("Stop now", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
            }
        }
    }
}

/** [icon] drawn as strokes in [tint] on a 24-unit grid, at [size]. */
@Composable
internal fun PathIcon(icon: RailIcon, tint: Color, size: androidx.compose.ui.unit.Dp) {
    val paths = remember(icon) { icon.paths.map { PathParser().parsePathString(it).toPath() } }
    Canvas(Modifier.size(size)) {
        scale(this.size.width / 24f, pivot = androidx.compose.ui.geometry.Offset.Zero) {
            // "More" is three dots: a zero-length round-capped segment draws as a dot, wider stroke.
            val width = if (icon == RailIcon.More) 3.2f else 2f
            paths.forEach {
                drawPath(it, tint, style = Stroke(width = width, cap = StrokeCap.Round, join = StrokeJoin.Round))
            }
        }
    }
}

@Composable
internal fun RailButton(icon: RailIcon, description: String, active: Boolean = false, onClick: () -> Unit) {
    Box(
        modifier = Modifier.size(44.dp).clip(CircleShape).background(if (active) AccentBlue else GlassColor)
            .clickable(onClick = onClick)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) {
        PathIcon(icon, if (active) Color.White else Color(0xFF14181F), 22.dp)
    }
}

/** Shown while automatic tracking is paused for a critical battery. Needs a decision, so it takes
 *  the bottom edge with its own Stop (the redesign's rule for anything covering the Stop pill).
 *  "Send now" posts one position without resuming; "Auto" overrides the pause. */
@Composable
internal fun BatteryPausedCard(
    lastError: String?,
    onSendNow: () -> Unit,
    onAuto: () -> Unit,
    onStop: () -> Unit,
    modifier: Modifier = Modifier,
    stopLabel: String = "Leave",
) {
    val danger = Color(0xFFC4271D)
    Column(
        modifier = modifier.fillMaxWidth().clip(RoundedCornerShape(22.dp)).background(Color(0xF5FFF0EE))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(7.dp)) {
            PathIcon(RailIcon.Battery, danger, 18.dp)
            Text(
                "Battery critical, updates paused",
                color = danger,
                fontSize = 13.5.sp,
                fontWeight = FontWeight.Bold,
            )
        }
        Text(
            "Others can't see you move until you send manually, plug in, or turn automatic updates back on.",
            color = Color(0xFF5D6675),
            fontSize = 11.5.sp,
        )
        if (lastError != null) {
            Text("Couldn't send: $lastError", color = danger, fontSize = 11.5.sp)
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(onClick = onSendNow, modifier = Modifier.weight(1f)) { Text("Send now") }
            OutlinedButton(onClick = onAuto, modifier = Modifier.weight(1f)) { Text("Auto") }
        }
        Row(
            modifier = Modifier.fillMaxWidth().height(40.dp).clip(RoundedCornerShape(20.dp))
                .background(StopRed).clickable(onClick = onStop),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.Center,
        ) {
            Box(Modifier.size(10.dp).clip(RoundedCornerShape(3.dp)).background(Color.White))
            Spacer(Modifier.width(8.dp))
            Text(stopLabel, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
        }
    }
}

@Composable
private fun InviteCodeDialog(code: String, onShare: () -> Unit, onDismiss: () -> Unit) {
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Invite code") },
        text = {
            Text(
                text = code,
                fontFamily = FontFamily.Monospace,
                fontSize = 26.sp,
                fontWeight = FontWeight.Bold,
                letterSpacing = 3.sp,
            )
        },
        confirmButton = { TextButton(onClick = onShare) { Text("Share invite link") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Close") } },
    )
}

/** Opens the session's web viewer (`/code/{code}`) in the browser: a race's watch code, as its invite code can't
 *  watch, else the invite code. */
private fun Context.openWebMap(membership: SessionMembership) {
    val url = "${BuildConfig.WEB_BASE_URL}/code/${membership.watchCode ?: membership.inviteCode}"
    startActivity(Intent(Intent.ACTION_VIEW, url.toUri()))
}

/** Opens the system share sheet with the session's invite link — matches iOS's header
 *  `ShareLink` (`InviteLink.shareMessage` in InviteLink.swift), which shares the same message format:
 *  a `{webBaseURL}/join/{inviteCode}` link (opens the iOS app, or a web page with the code and an
 *  App Store link elsewhere), the invite code, and a `/code/{inviteCode}` link for watching on the web. */
private fun Context.shareInviteLink(membership: SessionMembership) {
    val code = membership.inviteCode
    val message = "Join my DotWatcher session!\n\n" +
        "Tap to join in the app:\n${BuildConfig.WEB_BASE_URL}/join/$code\n\n" +
        "Invite code: $code\n\n" +
        "Just want to watch?\n${BuildConfig.WEB_BASE_URL}/code/${membership.watchCode ?: code}"
    val sendIntent = Intent(Intent.ACTION_SEND).apply {
        type = "text/plain"
        putExtra(Intent.EXTRA_TEXT, message)
    }
    startActivity(Intent.createChooser(sendIntent, "Share session"))
}
