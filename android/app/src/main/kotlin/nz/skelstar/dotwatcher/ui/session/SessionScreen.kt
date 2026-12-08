package nz.skelstar.dotwatcher.ui.session

import androidx.activity.compose.BackHandler
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ContentPaste
import androidx.compose.material.icons.outlined.Person
import androidx.compose.material.icons.outlined.Settings
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.foundation.selection.toggleable
import androidx.compose.ui.semantics.Role
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.LifecycleStartEffect
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.ui.start.TileSpan
import nz.skelstar.dotwatcher.ui.landing.openState
import nz.skelstar.dotwatcher.ui.landing.NearbyTile
import nz.skelstar.dotwatcher.AccountInfo
import nz.skelstar.dotwatcher.BuildConfig
import nz.skelstar.dotwatcher.SessionUiState
import nz.skelstar.dotwatcher.casual.CasualModel
import nz.skelstar.dotwatcher.crew.CrewModel
import nz.skelstar.dotwatcher.data.TileLayoutStore
import nz.skelstar.dotwatcher.events.EventsModel
import nz.skelstar.dotwatcher.ui.casual.BeforeYouGoSheet
import nz.skelstar.dotwatcher.blocks.BlocksModel
import nz.skelstar.dotwatcher.ui.theme.AppearanceMode
import java.time.Duration
import java.time.Instant
import nz.skelstar.dotwatcher.groups.groupTime
import nz.skelstar.dotwatcher.location.CASUAL_SESSION_ID
import nz.skelstar.dotwatcher.location.Fix
import nz.skelstar.dotwatcher.location.LocationTrackingService
import nz.skelstar.dotwatcher.location.TrackingState
import nz.skelstar.dotwatcher.ui.CodeBoxField
import nz.skelstar.dotwatcher.ui.crew.CrewFlow
import nz.skelstar.dotwatcher.ui.crew.CrewStage
import nz.skelstar.dotwatcher.ui.crew.CrewTile
import nz.skelstar.dotwatcher.ui.landing.EventSignButton
import nz.skelstar.dotwatcher.ui.landing.HoldSignButton
import nz.skelstar.dotwatcher.ui.theme.AppliedSignColors
import nz.skelstar.dotwatcher.ui.theme.PALETTE_FADE_MILLIS
import nz.skelstar.dotwatcher.ui.theme.animatedScreenColor
import nz.skelstar.dotwatcher.ui.landing.SignTile
import nz.skelstar.dotwatcher.ui.landing.SignTileSize
import nz.skelstar.dotwatcher.ui.start.AccountDot
import nz.skelstar.dotwatcher.ui.start.BackToMapTile
import nz.skelstar.dotwatcher.ui.start.EditableTile
import nz.skelstar.dotwatcher.ui.start.FirstThatFits
import nz.skelstar.dotwatcher.ui.start.GroupSignSample
import nz.skelstar.dotwatcher.ui.start.HelpSheet
import nz.skelstar.dotwatcher.ui.start.IconTile
import nz.skelstar.dotwatcher.ui.start.Sparkle
import nz.skelstar.dotwatcher.ui.start.StartTileGrid
import nz.skelstar.dotwatcher.ui.start.StatusTile
import nz.skelstar.dotwatcher.ui.start.TileEditBar
import nz.skelstar.dotwatcher.ui.start.TileEditor
import nz.skelstar.dotwatcher.ui.start.TileKind
import nz.skelstar.dotwatcher.ui.start.shownTiles
import nz.skelstar.dotwatcher.ui.start.tileGridSquares
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.landing.SignIcon
import nz.skelstar.dotwatcher.nearby.ActiveSessionConflict
import nz.skelstar.dotwatcher.nearby.NEARBY_MAX_TITLE_LENGTH
import nz.skelstar.dotwatcher.nearby.NearbyDraft
import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.ui.nearby.ActiveSessionDialog
import nz.skelstar.dotwatcher.ui.nearby.NearbyCreateSection
import nz.skelstar.dotwatcher.ui.nearby.NearbyJoinSheet
import nz.skelstar.dotwatcher.ui.groups.GroupSheet
import nz.skelstar.dotwatcher.ui.groups.GroupSign
import nz.skelstar.dotwatcher.ui.groups.GroupTile
import nz.skelstar.dotwatcher.ui.groups.GroupsOnMapSheet
import nz.skelstar.dotwatcher.groups.GroupsModel
import nz.skelstar.dotwatcher.groups.GroupOrganiserActions
import nz.skelstar.dotwatcher.network.SessionMembership

/** How often the nearby list refreshes by itself while the start screen is showing, matching iOS. Pulling the
 *  screen down refreshes at once; this only stops a screen left open from going stale, and each refresh takes a
 *  GPS fix, so it is slow. */
private const val EVENTS_REFRESH_MS = 3 * 60_000L

/**
 * Lets a signed-in runner either start a new session ([POST /sessions]) or join an existing one
 * by invite code ([POST /session-invites/{inviteCode}/join] with role "runner" — repo root
 * README.md, "Auth model"). Rejoining a session is only by typing its invite code again: iOS
 * removed its "Recent Sessions" card, and so has Android. iOS shows this screen only when there's
 * no active session; Android's single linear flow reaches it the same way (via [leaveSession][
 * nz.skelstar.dotwatcher.AppViewModel.leaveSession] or first sign-in).
 *
 * Laid out to match the real iOS screen (media-files/Simulator Screenshot ... 16.19.49 / 16.23.23
 * / 16.20.27.png): an app header, a signed-in status row, a single "Join a Session" card (session
 * creation lives behind a "Create one" link that opens a dialog, not a second inline card).
 *
 * No display-name field here or in the create dialog: iOS doesn't ask per-session either — it
 * auto-fills from the account's own registered display name on every login
 * (`LocationManager.swift`'s `authenticate(path:body:)` sets `runnerName =
 * session.user.displayName.uppercased()`), only falling back to a one-time 2-letter-initials
 * entry sheet in the rare case that's empty. Android leaves `displayName` unset on
 * create/join, which the server already defaults to the account's own display name
 * (`server/Controllers/SessionsController.cs`) — the same outcome as iOS's common path,
 * without needing to port that rarely-hit fallback sheet.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SessionScreen(
    state: SessionUiState,
    onCreateSession: (sessionName: String?, nearby: NearbyDraft?, alertOnJoin: Boolean) -> Unit,
    onJoinSession: (inviteCode: String) -> Unit,
    onSignOut: () -> Unit,
    account: AccountInfo,
    onDeleteAccount: (onError: (String) -> Unit) -> Unit,
    onSaveInitials: (String) -> Unit,
    blocks: BlocksModel,
    appearance: AppearanceMode,
    onAppearanceChange: (AppearanceMode) -> Unit,
    crew: CrewModel,
    casual: CasualModel,
    events: EventsModel,
    groups: GroupsModel,
    onStartCasual: (Duration) -> Unit,
    onJoinNearby: (sessionId: String, entryCode: String?) -> Unit,
    /** While out on a Go run: back to the Go map (this screen is reached from its "‹ Home"). */
    onBackToMap: () -> Unit = {},
    /** Groups: the organiser's controls for a group they organised (see [GroupSheet]). */
    organiserActions: ((SessionMembership) -> GroupOrganiserActions)? = null,
    activeSessionConflict: ActiveSessionConflict?,
    onEndActiveSessionAndCreate: () -> Unit,
    onDismissActiveSessionConflict: () -> Unit,
    hasPreciseLocation: Boolean,
    /** Where the person is now, for the Create dialog's map of the join area. */
    loadPreviewFix: (suspend () -> Fix?)? = null,
    /** Testers (the "tile-edit" feature) can edit the tiles, and see the What's new tile, which does nothing yet. */
    isTileTester: Boolean = false,
    /** A tapped server notification's `tap` to open here ("group:{id}", "join:{id}"); null when none. */
    pendingAlertTap: String? = null,
    onAlertTapHandled: () -> Unit = {},
) {
    var showJoinDialog by remember { mutableStateOf(false) }
    // Pull-to-refresh: the spinner shows until the nearby list has loaded.
    var refreshing by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    // A nearby run the person tapped, showing its join sheet; null when none is up.
    var nearbyCandidate by remember { mutableStateOf<NearbyEvent?>(null) }
    var joinAttempted by remember { mutableStateOf(false) }
    var showBeforeYouGo by remember { mutableStateOf(false) }
    val casualState by casual.state.collectAsState()
    val eventsState by events.state.collectAsState()
    val groupsState by groups.state.collectAsState()
    // Out on a Go run, reached from the map's "‹ Home": tracking carries on, and Go becomes "Back to the map".
    val trackingState by LocationTrackingService.state.collectAsState()
    val outOnGo = (trackingState as? TrackingState.Tracking)?.sessionId == CASUAL_SESSION_ID
    // "Join and Go now": once the group shows as joined, carry straight on to Go.
    var goAfterJoin by remember { mutableStateOf(false) }
    // Group end times count down; a minute is fine-grained enough.
    var now by remember { mutableStateOf(Instant.now()) }
    LaunchedEffect(Unit) {
        while (isActive) {
            delay(60_000)
            now = Instant.now()
        }
    }
    // The group whose row on the group sign was tapped, showing its sheet; null when none is up. Held by id so the
    // sheet follows the live list and goes when the group ends or the person leaves it.
    var openGroupId by remember { mutableStateOf<String?>(null) }
    var showGroupList by remember { mutableStateOf(false) }
    var showCreateDialog by remember { mutableStateOf(false) }
    // A tapped server notification: a group's sheet, or the join sheet for a group near you.
    LaunchedEffect(pendingAlertTap) {
        val tap = pendingAlertTap ?: return@LaunchedEffect
        onAlertTapHandled()
        when {
            tap.startsWith("group:") -> {
                val id = tap.removePrefix("group:")
                if (groups.state.value.joined.none { it.sessionId == id }) groups.refreshNow()
                if (groups.state.value.joined.any { it.sessionId == id }) openGroupId = id
            }
            tap.startsWith("join:") -> {
                val id = tap.removePrefix("join:")
                events.refreshNow()
                events.state.value.joinable.firstOrNull { it.sessionId == id }?.let {
                    joinAttempted = false
                    nearbyCandidate = it
                }
            }
        }
    }
    var showAccount by remember { mutableStateOf(false) }
    var showSettings by remember { mutableStateOf(false) }
    var showHelp by remember { mutableStateOf(false) }
    var crewStage by remember { mutableStateOf(CrewStage.None) }
    val crewState by crew.state.collectAsState()

    // Crew changes on other people's phones (a code redeemed, a removal), and there are no push
    // notifications, so pick it up whenever this screen comes back to the front.
    LifecycleResumeEffect(Unit) {
        crew.refresh()
        casual.refresh()
        events.refresh()
        groups.refresh()
        onPauseOrDispose { }
    }

    // Runs near the person change as people arrive and the organiser moves the join location. Pulling the screen
    // down refreshes at once; this slower refresh only keeps a screen that is left open from going stale. It
    // runs while the app is visible (screen on, app in front) and not while tracking: the map replaces this
    // screen then. Each refresh takes a one-off GPS fix, hence the long interval.
    val lifecycleOwner = LocalLifecycleOwner.current
    LaunchedEffect(lifecycleOwner) {
        lifecycleOwner.lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (isActive) {
                delay(EVENTS_REFRESH_MS)
                events.refresh()
            }
        }
    }

    // The nearby tile: the runs people nearby can join, or the placeholder while there's no position to look near.
    val nearby = eventsState.joinable.ifEmpty { eventsState.events.take(1) }
    // With several runs, whether their rows are showing. Closed again each time you come back.
    var nearbyOpen by remember { mutableStateOf(false) }
    LifecycleStartEffect(Unit) { onStopOrDispose { nearbyOpen = false } }
    // Where the person put the tiles, and edit mode (testers only).
    val context = LocalContext.current
    val editor = remember { TileEditor(TileLayoutStore(context)) }
    val editing = editor.isEditing
    // Taken off "tile-edit", the controls go; the layout stays.
    LaunchedEffect(isTileTester) { if (!isTileTester) editor.finish() }
    BackHandler(enabled = editing) { editor.finish() }
    LaunchedEffect(editing) { nearbyOpen = false }
    val isHere: (TileKind) -> Boolean = { kind ->
        when (kind) {
            // Does nothing yet, so testers only.
            TileKind.News -> isTileTester
            // Hidden entirely until the server says it has crew (see CrewTile).
            TileKind.Crew -> crewState.isAvailable
            // The groups the person is in: who sees them by name.
            TileKind.Group -> groupsState.joined.isNotEmpty()
            TileKind.Go -> outOnGo || casualState.isAvailable
            TileKind.Event -> nearby.isNotEmpty()
            else -> true
        }
    }
    // In edit mode every tile is here, so even one that is hidden today can be put somewhere.
    val tiles = shownTiles(
        editor.layout.spans,
        nearbyRows = if (nearbyOpen && !editing && nearby.size > 1) nearby.size else 0,
        goIsShort = outOnGo && !editing,
        groupCount = if (editing) 1 else groupsState.joined.size,
    ) { editing || isHere(it) }

    // Every tile on one grid in one scroll, floating to the top, with any error under them. Kept inside the system
    // bars (the map screens allow for the bars themselves).
    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(animatedScreenColor())
            .safeDrawingPadding(),
    ) {
        if (editing) TileEditBar(editor)
        PullToRefreshBox(
            isRefreshing = refreshing,
            onRefresh = {
                scope.launch {
                    refreshing = true
                    crew.refresh()
                    casual.refresh()
                    groups.refresh()
                    events.refreshNow()
                    refreshing = false
                }
            },
            modifier = Modifier.weight(1f).fillMaxWidth(),
        ) {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(16.dp),
            ) {
                StartTileGrid(
                    tiles,
                    Modifier.fillMaxWidth().tileGridSquares(editor),
                    // Two spare rows, so there's room to drop a tile under the others.
                    minRows = if (editing) (tiles.maxOfOrNull { it.span.y + it.span.h } ?: 0) + 2 else 0,
                    onMetrics = { editor.metrics = it },
                    raised = editor.selected,
                ) { tile ->
                    val span = tile.span
                    val large = span.w > 1
                    // The line under a nearby tile's title, only at full width.
                    val fullWidth = span.w >= 6
                    val signSize = when (span.w) {
                        1 -> SignTileSize.IconOnly
                        2 -> SignTileSize.Small
                        else -> SignTileSize.Regular
                    }
                    EditableTile(
                        tile = tile,
                        editor = editor,
                        // Holding Go starts a run.
                        canHoldToEdit = isTileTester && tile.kind != TileKind.Go,
                        faded = editing && !isHere(tile.kind),
                    ) {
                        when (tile.kind) {
                            TileKind.Wordmark -> Wordmark()
                            TileKind.Status -> StatusTile(isTracking = outOnGo, isSmall = span.w == 1)
                            TileKind.News -> IconTile("What's new", onClick = {}, line = "Recent changes", large = large) { Sparkle(it) }
                            TileKind.Help -> IconTile("Help", onClick = { showHelp = true }, line = "How it works", large = large) { ink ->
                                Text("?", color = ink, style = TextStyle(fontFamily = SignFontFamily, fontSize = 26.sp))
                            }
                            TileKind.Account -> IconTile("Account", onClick = { showAccount = true }, line = "Your account", large = large) { ink ->
                                if (account.displayName.isBlank()) {
                                    Icon(Icons.Outlined.Person, contentDescription = null, tint = ink)
                                } else {
                                    AccountDot(account.displayName)
                                }
                            }
                            // App preferences; the same sheet as the gear on the map rail.
                            TileKind.Settings -> IconTile("Settings", onClick = { showSettings = true }, line = "This phone", large = large) { ink ->
                                Icon(Icons.Outlined.Settings, contentDescription = null, tint = ink)
                            }
                            TileKind.Crew -> CrewTile(
                                state = crewState,
                                crewOut = if (casualState.isAvailable) casualState.crewOut else null,
                                span = span,
                                onClick = { crewStage = CrewStage.List },
                            )
                            TileKind.Group -> if (span.w < 6 || span.h == 1) {
                                GroupTile(
                                    groups = groupsState.joined,
                                    span = span,
                                    onOpen = { openGroupId = it.sessionId },
                                    onOpenList = { showGroupList = true },
                                )
                            } else if (groupsState.joined.isEmpty()) {
                                GroupSignSample()
                            } else {
                                GroupSign(groups = groupsState.joined, onOpen = { openGroupId = it.sessionId })
                            }
                            TileKind.Go -> if (outOnGo && !editing) {
                                BackToMapTile(isSmall = span.w < 4, onClick = onBackToMap)
                            } else {
                                HoldSignButton(
                                    title = "Go",
                                    subtitle = "Hold to start",
                                    crewOut = if (casualState.isAvailable) casualState.crewOut ?: 0 else 0,
                                    showsBar = span.h >= 3,
                                    compact = span.w < 4,
                                    onComplete = { showBeforeYouGo = true },
                                )
                            }
                            TileKind.Event -> NearbyTileContent(
                                // A run's row while the tile is open, or the tile itself.
                                runs = if (tile.index > 0) listOfNotNull(nearby.getOrNull(tile.index - 1)) else nearby,
                                span = span,
                                isOpen = nearbyOpen,
                                onToggle = { nearbyOpen = !nearbyOpen },
                                onJoin = {
                                    joinAttempted = false
                                    nearbyCandidate = it
                                },
                            )
                            TileKind.Join -> SignTile(
                                title = "Join",
                                subtitle = if (span.w >= 4) "Enter an invite code" else "Invite code",
                                size = signSize,
                                spokenSubtitle = "Enter an invite code",
                                icon = SignIcon.Enter,
                                enabled = state !is SessionUiState.Loading,
                                onClick = { showJoinDialog = true },
                            )
                            TileKind.Create -> SignTile(
                                title = "Create",
                                subtitle = if (span.w >= 4) "Set up a new run for others" else "New run",
                                size = signSize,
                                spokenSubtitle = "Set up a new run for others",
                                icon = SignIcon.Plus,
                                enabled = state !is SessionUiState.Loading,
                                onClick = { showCreateDialog = true },
                            )
                        }
                    }
                }

                groupsState.error?.let { Text(text = it, color = MaterialTheme.colorScheme.error) }
                when (state) {
                    is SessionUiState.Loading -> CircularProgressIndicator()
                    is SessionUiState.Error -> Text(text = state.message, color = MaterialTheme.colorScheme.error)
                    SessionUiState.Idle -> Unit
                }
            }
        }
    }

    if (showHelp) HelpSheet(onDismiss = { showHelp = false })

    if (showGroupList) {
        GroupsOnMapSheet(
            groups = groupsState.joined,
            now = now,
            onLeave = { groups.leave(it) },
            onDismiss = { showGroupList = false },
            error = groupsState.error,
            isOut = outOnGo,
            organiserActions = organiserActions,
        )
    }

    val openGroup = groupsState.joined.firstOrNull { it.sessionId == openGroupId }
    LaunchedEffect(openGroupId, openGroup == null) {
        // Left or ended (here or on another phone): forget it, so joining again later doesn't reopen the sheet.
        if (openGroupId != null && openGroup == null) openGroupId = null
    }
    openGroup?.let { group ->
        GroupSheet(
            group = group,
            isOut = outOnGo,
            time = groupTime(group.endsAt, now),
            onLeave = { groups.leave(group.sessionId) },
            onDismiss = { openGroupId = null },
            error = groupsState.error,
            organiser = organiserActions?.takeIf { group.isOwner }?.invoke(group),
        )
    }

    if (showBeforeYouGo) {
        BeforeYouGoSheet(
            me = account.displayName,
            crew = crewState.members,
            visibleToCrew = casualState.visibleToCrew,
            visibleToNonCrew = casualState.visibleToNonCrew,
            hideStartArea = casualState.hideStartArea,
            error = casualState.error,
            onCrewVisibleChange = casual::setVisibleToCrew,
            onVisibleChange = casual::setVisibleToNonCrew,
            onHideStartAreaChange = casual::setHideStartArea,
            groups = groupsState.joined,
            onGo = { duration ->
                showBeforeYouGo = false
                casual.clearError()
                onStartCasual(duration)
            },
            onDismiss = {
                showBeforeYouGo = false
                casual.clearError()
            },
        )
    }

    if (showAccount) {
        AccountSheet(
            account = account,
            onSignOut = {
                showAccount = false
                onSignOut()
            },
            onDeleteAccount = onDeleteAccount,
            onSaveInitials = onSaveInitials,
            blocks = blocks,
            onDismiss = { showAccount = false },
            showNickname = crewState.isAvailable,
            nickname = crewState.nickname,
            nicknameError = crewState.nicknameError,
            onSaveNickname = { crew.setNickname(it) },
            onEditNickname = crew::clearNicknameError,
        )
    }

    if (showSettings) {
        SettingsSheet(
            appearance = appearance,
            onAppearanceChange = onAppearanceChange,
            onDismiss = { showSettings = false },
            onEditTiles = if (isTileTester) {
                {
                    showSettings = false
                    editor.start()
                }
            } else {
                null
            },
        )
    }

    CrewFlow(crew = crew, state = crewState, stage = crewStage, onStage = { crewStage = it })

    nearbyCandidate?.let { event ->
        NearbyJoinSheet(
            event = event,
            state = if (joinAttempted) state else SessionUiState.Idle,
            onJoin = { entryCode ->
                event.sessionId?.let {
                    joinAttempted = true
                    goAfterJoin = false
                    onJoinNearby(it, entryCode)
                }
            },
            onDismiss = { nearbyCandidate = null },
            // Only before Go: someone already out just joins, and goes back to the map.
            onJoinAndGo = if (!outOnGo && casualState.isAvailable) {
                { entryCode ->
                    event.sessionId?.let {
                        joinAttempted = true
                        goAfterJoin = true
                        onJoinNearby(it, entryCode)
                    }
                }
            } else {
                null
            },
        )
        // A group join stays on this screen, so close the sheet once the group shows as joined; "Join and Go
        // now" then carries on to "Before you go".
        LaunchedEffect(groupsState.joined, event.sessionId) {
            if (groupsState.joined.any { it.sessionId == event.sessionId }) {
                nearbyCandidate = null
                if (goAfterJoin) {
                    goAfterJoin = false
                    showBeforeYouGo = true
                }
            }
        }
    }

    if (activeSessionConflict != null) {
        ActiveSessionDialog(
            onEndAndCreate = onEndActiveSessionAndCreate,
            onDismiss = onDismissActiveSessionConflict,
        )
    }

    if (showJoinDialog) {
        JoinSessionDialog(
            enabled = state !is SessionUiState.Loading,
            onJoin = { code ->
                showJoinDialog = false
                onJoinSession(code)
            },
            onCancel = { showJoinDialog = false },
        )
    }

    if (showCreateDialog) {
        CreateSessionDialog(
            enabled = state !is SessionUiState.Loading,
            nearbyAvailable = eventsState.isAvailable,
            hasPreciseLocation = hasPreciseLocation,
            onCreate = { sessionName, nearby, alertOnJoin ->
                showCreateDialog = false
                onCreateSession(sessionName, nearby, alertOnJoin)
            },
            onCancel = { showCreateDialog = false },
            loadPreviewFix = loadPreviewFix,
        )
    }
}

/** The nearby tile at [span]. One run: its name, to join. Several: how many, and a tap opens and closes their rows.
 *  With nothing nearby, edit mode's sample to place. Matches iOS's `nearbyTile`. */
@Composable
private fun NearbyTileContent(
    runs: List<NearbyEvent>,
    span: TileSpan,
    isOpen: Boolean,
    onToggle: () -> Unit,
    onJoin: (NearbyEvent) -> Unit,
) {
    val run = runs.singleOrNull()
    val joinable = run?.sessionId != null
    val folds = runs.size > 1
    val eyebrow = when {
        run == null -> "Nearby"
        run.needsCode == true -> "${run.eyebrow} · Code needed"
        else -> run.eyebrow
    }
    val title = run?.title ?: if (folds) "${runs.size} runs nearby" else "A run near you"
    val subtitle = run?.subtitle ?: when {
        !folds -> "Shows here when one is close"
        isOpen -> "Tap to hide them"
        else -> "Tap to see them"
    }
    val onClick: () -> Unit = {
        if (folds) onToggle() else if (run != null && joinable) onJoin(run)
    }
    if (span.h == 1 || span.w < 4) {
        NearbyTile(
            title = if (folds && span.h > 1) "${runs.size} nearby" else title,
            spokenLabel = "$eyebrow. $title. $subtitle",
            icon = if (folds) foldIcon(isOpen) else if (joinable) SignIcon.Enter else SignIcon.Right,
            isRow = span.h == 1,
            onClick = onClick,
            isOpen = isOpen.takeIf { folds },
        )
    } else {
        EventSignButton(
            eyebrow = eyebrow,
            title = if (folds) "${runs.size} runs" else title,
            subtitle = subtitle,
            organiser = run?.organiser,
            // Joining, so the Join sign's arrow into a door, still (only Go's chevrons bounce).
            icon = if (folds) foldIcon(isOpen) else if (joinable) SignIcon.Enter else SignIcon.Chevrons,
            showsSubtitle = span.w >= 6,
            onClick = onClick,
            modifier = Modifier.openState(isOpen.takeIf { folds }),
        )
    }
}

private fun foldIcon(isOpen: Boolean) = if (isOpen) SignIcon.Up else SignIcon.Down

/** The wordmark and, under it, [BuildConfig.VERSION_NAME] with the server palette's name (the release name), as on
 *  iOS; no build number or commit. No background. The first size that fits its 4x1 tile: the grid doesn't grow, so
 *  a narrow phone or a larger font size steps down. */
@Composable
private fun Wordmark() {
    // The dot is the Go colour with the initials in the Sign background colour, when the server has a palette.
    val palette = AppliedSignColors.palette
    val dotColor by animateColorAsState(
        palette?.goBg ?: MaterialTheme.colorScheme.primary, tween(PALETTE_FADE_MILLIS), label = "dot",
    )
    val initialsColor by animateColorAsState(
        palette?.altBg ?: MaterialTheme.colorScheme.onPrimary, tween(PALETTE_FADE_MILLIS), label = "initials",
    )
    val type = MaterialTheme.typography
    val lettering = @Composable { style: TextStyle, dot: Dp ->
        Column {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(text = "dot", maxLines = 1, softWrap = false, style = style)
                Box(
                    modifier = Modifier
                        .padding(horizontal = 4.dp)
                        .size(dot)
                        .background(dotColor, CircleShape),
                    contentAlignment = Alignment.Center,
                ) {
                    Text(text = "DW", style = type.labelSmall, color = initialsColor)
                }
                Text(text = "watchr", maxLines = 1, softWrap = false, style = style)
            }
            Text(
                // The version and the palette's name, which is the release name for now. No build number.
                text = listOfNotNull("v${BuildConfig.VERSION_NAME}", palette?.name).joinToString(" · "),
                style = type.labelSmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
    FirstThatFits {
        lettering(type.headlineLarge, 32.dp)
        lettering(type.headlineMedium, 28.dp)
        lettering(type.headlineSmall, 24.dp)
    }
}

/** The invite-code entry that used to be the inline "Join a Session" card: paste or type the six
 *  characters, then join. Opened from the Join sign. */
@Composable
private fun JoinSessionDialog(
    enabled: Boolean,
    onJoin: (inviteCode: String) -> Unit,
    onCancel: () -> Unit,
) {
    var inviteCode by remember { mutableStateOf("") }
    val clipboard = LocalClipboardManager.current

    Dialog(onDismissRequest = onCancel) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier
                .fillMaxWidth()
                .background(MaterialTheme.colorScheme.surface, RoundedCornerShape(20.dp))
                .padding(24.dp),
        ) {
            Text(
                text = "Enter your invite code",
                textAlign = TextAlign.Center,
                style = MaterialTheme.typography.titleLarge,
            )
            Spacer(modifier = Modifier.height(12.dp))
            TextButton(onClick = {
                clipboard.getText()?.text?.let { pasted -> inviteCode = pasted }
            }) {
                Icon(
                    imageVector = Icons.Default.ContentPaste,
                    contentDescription = null,
                    modifier = Modifier.size(18.dp),
                )
                Spacer(modifier = Modifier.width(4.dp))
                Text("Paste")
            }
            Spacer(modifier = Modifier.height(8.dp))
            CodeBoxField(
                value = inviteCode,
                onValueChange = { inviteCode = it },
                length = 6,
            )
            Spacer(modifier = Modifier.height(12.dp))
            // Joining makes you a group member: say who sees you before you do it, as on iOS.
            Text(
                text = "Everyone in the group sees you by name on their map, wherever they are, while you're out. " +
                    "Nobody sees you until you press Go.",
                textAlign = TextAlign.Center,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Spacer(modifier = Modifier.height(20.dp))
            Button(
                onClick = { onJoin(inviteCode) },
                // Requires the full 6 characters, matching iOS's noSessionJoinCard
                // (`disabled(... || noSessionInviteCode.count < 6)`).
                enabled = enabled && inviteCode.length == 6,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text("Join Session")
            }
            Spacer(modifier = Modifier.height(4.dp))
            TextButton(onClick = onCancel, modifier = Modifier.fillMaxWidth()) {
                Text("Cancel")
            }
        }
    }
}

/** Matches iOS's "Create a New Session" sheet (media-files/Simulator Screenshot ...
 *  16.20.27.png): a centered title/subtitle, an 8-box session-name field, a filled action
 *  button, and a plain-text cancel row — reached from [SessionScreen]'s "Create one" link
 *  rather than being a second card on the main screen.
 *
 * A plain [Dialog] rather than [AlertDialog]: Material3's AlertDialog hard-codes a tinted
 * `surfaceContainerHigh` background and generous title/content padding that read as a stock
 * Android sheet rather than iOS's plain white, tightly-spaced card — using Dialog gives full
 * control over both to match. */
@Composable
private fun CreateSessionDialog(
    enabled: Boolean,
    nearbyAvailable: Boolean,
    hasPreciseLocation: Boolean,
    onCreate: (sessionName: String?, nearby: NearbyDraft?, alertOnJoin: Boolean) -> Unit,
    onCancel: () -> Unit,
    loadPreviewFix: (suspend () -> Fix?)? = null,
) {
    var sessionName by remember { mutableStateOf("") }
    var nearby by remember { mutableStateOf(NearbyDraft()) }
    // "Get a notification when someone joins (in app)": off by default.
    var alertOnJoin by remember { mutableStateOf(false) }
    // With nearby on the name becomes a public title and the code-style box goes away.
    val nearbyIsOn = nearbyAvailable && nearby.isOn

    Dialog(onDismissRequest = onCancel) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier
                .fillMaxWidth()
                .background(MaterialTheme.colorScheme.surface, RoundedCornerShape(20.dp))
                .verticalScroll(rememberScrollState())
                .padding(24.dp),
        ) {
            Text(
                text = "Create a New Session",
                textAlign = TextAlign.Center,
                style = MaterialTheme.typography.titleLarge,
            )
            Spacer(modifier = Modifier.height(12.dp))
            if (nearbyIsOn) {
                Text(
                    text = "Give your run a title. People nearby will see it. You'll still get an invite code to share.",
                    textAlign = TextAlign.Center,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                Spacer(modifier = Modifier.height(20.dp))
                OutlinedTextField(
                    value = nearby.title,
                    onValueChange = { if (it.length <= NEARBY_MAX_TITLE_LENGTH) nearby = nearby.copy(title = it) },
                    label = { Text("Title") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
            } else {
                Text(
                    text = "Give your session a name. You'll get an invite code to share with others.",
                    textAlign = TextAlign.Center,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                Spacer(modifier = Modifier.height(20.dp))
                CodeBoxField(
                    value = sessionName,
                    onValueChange = { sessionName = it },
                    length = 8,
                    modifier = Modifier.fillMaxWidth(),
                )
            }
            Spacer(modifier = Modifier.height(20.dp))
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .toggleable(value = alertOnJoin, role = Role.Switch, onValueChange = { alertOnJoin = it }),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text("Get a notification when someone joins (in app)", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
                Switch(checked = alertOnJoin, onCheckedChange = null)
            }
            Text(
                "You'll get a notification on this phone when someone joins your group.",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.fillMaxWidth(),
            )
            if (nearbyAvailable) {
                Spacer(modifier = Modifier.height(20.dp))
                NearbyCreateSection(
                    draft = nearby,
                    onChange = { nearby = it },
                    hasPreciseLocation = hasPreciseLocation,
                    loadPreviewFix = loadPreviewFix,
                )
            }
            Spacer(modifier = Modifier.height(20.dp))
            Button(
                onClick = { onCreate(sessionName.ifBlank { null }, nearby.takeIf { nearbyIsOn }, alertOnJoin) },
                enabled = enabled && if (nearbyIsOn) {
                    nearby.trimmedTitle.isNotEmpty() && hasPreciseLocation && nearby.isEntryCodeValid
                } else {
                    sessionName.isEmpty() || sessionName.length >= 4
                },
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text("Create Session")
            }
            Spacer(modifier = Modifier.height(4.dp))
            TextButton(onClick = onCancel, modifier = Modifier.fillMaxWidth()) {
                Text("Cancel")
            }
        }
    }
}
