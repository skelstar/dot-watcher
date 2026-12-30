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
import androidx.compose.material3.Text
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
import nz.skelstar.dotwatcher.ui.map.initialsFor
import nz.skelstar.dotwatcher.ui.start.TileSpan
import nz.skelstar.dotwatcher.ui.landing.openState
import nz.skelstar.dotwatcher.ui.landing.NearbyTile
import nz.skelstar.dotwatcher.AccountInfo
import nz.skelstar.dotwatcher.data.EmailPromptPrefs
import nz.skelstar.dotwatcher.BuildConfig
import nz.skelstar.dotwatcher.InviteLookup
import nz.skelstar.dotwatcher.SessionUiState
import nz.skelstar.dotwatcher.groups.RaceEntry
import nz.skelstar.dotwatcher.casual.CasualModel
import nz.skelstar.dotwatcher.ui.colorFor
import nz.skelstar.dotwatcher.ui.landing.GoCrewDot
import nz.skelstar.dotwatcher.crew.CrewUiState
import nz.skelstar.dotwatcher.casual.CrewOutRunner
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
import nz.skelstar.dotwatcher.groups.CreateGroupOutcome
import nz.skelstar.dotwatcher.groups.NewGroupDraft
import nz.skelstar.dotwatcher.ui.groups.NewGroupSheet
import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.ui.nearby.NearbyJoinSheet
import nz.skelstar.dotwatcher.ui.groups.GroupSheet
import nz.skelstar.dotwatcher.ui.groups.GroupSign
import nz.skelstar.dotwatcher.ui.groups.GuestGroupEndedSheet
import nz.skelstar.dotwatcher.ui.auth.inviteCodeFromPasted
import nz.skelstar.dotwatcher.ui.groups.GroupTile
import nz.skelstar.dotwatcher.ui.groups.GroupsOnMapSheet
import nz.skelstar.dotwatcher.groups.GroupShownBy
import nz.skelstar.dotwatcher.groups.shownByChoice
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
    onCreateGroup: suspend (NewGroupDraft) -> CreateGroupOutcome,
    onEndGroupThenCreate: suspend (sessionId: String, NewGroupDraft) -> CreateGroupOutcome,
    onJoinSession: (inviteCode: String, entry: RaceEntry?) -> Unit,
    /** Looks a group up by its code, before its join sheet opens. */
    onLookUpInvite: suspend (code: String) -> InviteLookup,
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
    onJoinNearby: (sessionId: String, entryCode: String?, entry: RaceEntry?) -> Unit,
    /** While out on a Go run: back to the Go map (this screen is reached from its "‹ Home"). */
    onBackToMap: () -> Unit = {},
    /** Groups: the organiser's controls for a group they organised (see [GroupSheet]). */
    organiserActions: ((SessionMembership) -> GroupOrganiserActions)? = null,
    hasPreciseLocation: Boolean,
    /** Where the person is now, for the Create dialog's map of the join area. */
    loadPreviewFix: (suspend () -> Fix?)? = null,
    /** Testers (the "tile-edit" feature) can edit the tiles, and see the What's new tile, which does nothing yet. */
    isTileTester: Boolean = false,
    /** The "map-pins" feature: Settings offers the pin size. */
    hasMapPins: Boolean = false,
    /** A tapped server notification's `tap` to open here ("group:{id}", "join:{id}"); null when none. */
    pendingAlertTap: String? = null,
    onAlertTapHandled: () -> Unit = {},
    /** A group's join link (.ai/plans/scan-and-run.md, step 5): opens the code entry with it filled in, so the person
     *  taps Next to see the group. Never joins on its own. [onLinkHandled] clears it. */
    linkCode: String? = null,
    onLinkHandled: () -> Unit = {},
    /** A guest makes a full account (.ai/plans/scan-and-run.md, step 6); the callback gets null on success. */
    onMakeAccount: (email: String, password: String, initials: String, onDone: (String?) -> Unit) -> Unit = { _, _, _, _ -> },
    /** Adds an email to the account and sends the link that confirms it (.ai/plans/password-reset.md); the callback gets
     *  null on success. */
    onAddEmail: (email: String, onDone: (String?) -> Unit) -> Unit = { _, onDone -> onDone(null) },
) {
    var showMakeAccount by remember { mutableStateOf(false) }
    var showAddEmail by remember { mutableStateOf(false) }
    // A full account with no confirmed email is asked for one, at most once a day.
    val emailPromptContext = LocalContext.current
    LaunchedEffect(account) {
        val now = System.currentTimeMillis()
        if (EmailPromptPrefs.shouldAsk(account.needsEmail, account.isGuest, EmailPromptPrefs.lastAskedAt(emailPromptContext), now)) {
            EmailPromptPrefs.markAsked(emailPromptContext, now)
            showAddEmail = true
        }
    }
    var showJoinDialog by remember { mutableStateOf(false) }
    var joinDialogCode by remember { mutableStateOf("") }
    // Pull-to-refresh: the spinner shows until the nearby list has loaded.
    var refreshing by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    // A nearby run the person tapped, showing its join sheet; null when none is up.
    var nearbyCandidate by remember { mutableStateOf<NearbyEvent?>(null) }
    // A group found by the code typed, showing the same join sheet; null when none is up.
    var codeCandidate by remember { mutableStateOf<InviteLookup.Found?>(null) }
    var joinAttempted by remember { mutableStateOf(false) }
    var showBeforeYouGo by remember { mutableStateOf(false) }
    val casualState by casual.state.collectAsState()
    val eventsState by events.state.collectAsState()
    val groupsState by groups.state.collectAsState()
    LaunchedEffect(linkCode, groupsState.loaded) {
        val code = linkCode ?: return@LaunchedEffect
        if (!groupsState.loaded) return@LaunchedEffect
        // Already in it: a guest who just joined from the sign-in screen, say.
        if (groupsState.joined.none { it.inviteCode.equals(code, ignoreCase = true) }) {
            joinDialogCode = code
            showJoinDialog = true
        }
        onLinkHandled()
    }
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
        when {
            // A guest (joined a race without an account, .ai/plans/scan-and-run.md) gets their race and Go. Crew, a new
            // group and the groups nearby need an account; the server refuses guests all three.
            account.isGuest && kind in setOf(TileKind.Crew, TileKind.Create, TileKind.Event) -> false
            else -> when (kind) {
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
                                    crewOut = if (casualState.isAvailable) {
                                        goCrewDots(casualState.crewOutRunners.orEmpty(), crewState)
                                    } else {
                                        emptyList()
                                    },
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
                                subtitle = if (span.w >= 4) "Set up a new group for others" else "New group",
                                size = signSize,
                                spokenSubtitle = "Set up a new group for others",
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

    // A guest's group has ended (.ai/plans/scan-and-run.md): say so, and offer another code or deleting now. Once per
    // run of the app; the server stops listing an ended group.
    var guestEndedDismissed by remember { mutableStateOf(false) }
    if (account.isGuest && groupsState.loaded && groupsState.joined.isEmpty() && !guestEndedDismissed) {
        GuestGroupEndedSheet(
            groupName = groupsState.lastGroup?.sessionName,
            endsAt = groupsState.lastGroup?.endsAt,
            onEnterCode = {
                guestEndedDismissed = true
                showJoinDialog = true
            },
            onDeleteData = onDeleteAccount,
            onMakeAccount = { showMakeAccount = true },
            onDismiss = { guestEndedDismissed = true },
        )
    }

    if (showMakeAccount) {
        MakeAccountDialog(onSubmit = onMakeAccount, onDismiss = { showMakeAccount = false })
    }

    if (showAddEmail) {
        AddEmailDialog(
            initialEmail = account.email.orEmpty(),
            onSubmit = onAddEmail,
            onDismiss = { showAddEmail = false },
        )
    }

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
            isGuest = account.isGuest,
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
            onMakeAccount = {
                showAccount = false
                showMakeAccount = true
            },
            onAddEmail = {
                showAccount = false
                showAddEmail = true
            },
        )
    }

    if (showSettings) {
        SettingsSheet(
            appearance = appearance,
            onAppearanceChange = onAppearanceChange,
            onDismiss = { showSettings = false },
            showPinSize = hasMapPins,
            initials = initialsFor(account.displayName),
            raceNumber = groupsState.joined.firstOrNull { it.shownByChoice == GroupShownBy.Number }?.raceNumber,
            isGuest = account.isGuest,
            onMakeAccount = {
                showSettings = false
                showMakeAccount = true
            },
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
            onJoin = { entryCode, entry ->
                event.sessionId?.let {
                    joinAttempted = true
                    goAfterJoin = false
                    onJoinNearby(it, entryCode, entry)
                }
            },
            onDismiss = { nearbyCandidate = null },
            // Only before Go: someone already out just joins, and goes back to the map.
            onJoinAndGo = if (!outOnGo && casualState.isAvailable) {
                { entryCode, entry ->
                    event.sessionId?.let {
                        joinAttempted = true
                        goAfterJoin = true
                        onJoinNearby(it, entryCode, entry)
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

    codeCandidate?.let { found ->
        NearbyJoinSheet(
            event = found.event,
            state = if (joinAttempted) state else SessionUiState.Idle,
            onJoin = { _, entry ->
                joinAttempted = true
                goAfterJoin = false
                onJoinSession(found.code, entry)
            },
            onDismiss = { codeCandidate = null },
            onEnterAnotherCode = {
                codeCandidate = null
                showJoinDialog = true
            },
            onJoinAndGo = if (!outOnGo && casualState.isAvailable) {
                { _, entry ->
                    joinAttempted = true
                    goAfterJoin = true
                    onJoinSession(found.code, entry)
                }
            } else {
                null
            },
        )
        // As for a nearby group: close once the group shows as joined, found by the code it was joined with.
        LaunchedEffect(groupsState.joined, found.code) {
            if (groupsState.joined.any { it.inviteCode.equals(found.code, ignoreCase = true) }) {
                codeCandidate = null
                if (goAfterJoin) {
                    goAfterJoin = false
                    showBeforeYouGo = true
                }
            }
        }
    }

    if (showJoinDialog) {
        JoinSessionDialog(
            initialCode = joinDialogCode,
            onLookUp = onLookUpInvite,
            onFound = { found ->
                showJoinDialog = false
                joinDialogCode = ""
                joinAttempted = false
                codeCandidate = found
            },
            onCancel = {
                showJoinDialog = false
                joinDialogCode = ""
            },
        )
    }

    if (showCreateDialog) {
        NewGroupSheet(
            nearbyAvailable = eventsState.isAvailable,
            hasPreciseLocation = hasPreciseLocation,
            onCreate = onCreateGroup,
            onEndThenCreate = onEndGroupThenCreate,
            onDismiss = { created ->
                showCreateDialog = false
                // Made while out on Go: back to the Go map, where the group now sees them (as iOS).
                if (created != null && outOnGo) onBackToMap()
            },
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
            organiser = run?.organiser,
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
 *  characters, then Next looks the group up and opens its join sheet ([onFound]). What went wrong shows here.
 *  Opened from the Join sign. */
@Composable
internal fun JoinSessionDialog(
    onLookUp: suspend (code: String) -> InviteLookup,
    onFound: (InviteLookup.Found) -> Unit,
    onCancel: () -> Unit,
    /** Filled in from a join link (.ai/plans/scan-and-run.md, step 5). */
    initialCode: String = "",
) {
    var inviteCode by remember { mutableStateOf(initialCode) }
    var looking by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    // The lookup didn't reach the server (no signal): the code stays, and Next reads "Try again".
    var canRetry by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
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
                // A link the race's web page copied gives its code (.ai/plans/scan-and-run.md).
                clipboard.getText()?.text?.let { pasted -> inviteCode = inviteCodeFromPasted(pasted) ?: pasted }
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
            // Next shows the group, and who will see you, before you join (the join sheet), as on iOS.
            Text(
                text = "Next you'll see the group and who will see you, before you join.",
                textAlign = TextAlign.Center,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            error?.let {
                Spacer(modifier = Modifier.height(8.dp))
                Text(text = it, textAlign = TextAlign.Center, color = MaterialTheme.colorScheme.error)
            }
            Spacer(modifier = Modifier.height(20.dp))
            Button(
                onClick = {
                    looking = true
                    error = null
                    canRetry = false
                    scope.launch {
                        when (val result = onLookUp(inviteCode)) {
                            is InviteLookup.Found -> onFound(result)
                            is InviteLookup.Failed -> {
                                error = result.message
                                canRetry = result.canRetry
                            }
                        }
                        looking = false
                    }
                },
                // Requires the full 6 characters, matching iOS's code sheet.
                enabled = !looking && inviteCode.length == 6,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(
                    when {
                        looking -> "Looking…"
                        canRetry -> "Try again"
                        else -> "Next"
                    },
                )
            }
            Spacer(modifier = Modifier.height(4.dp))
            TextButton(onClick = onCancel, modifier = Modifier.fillMaxWidth()) {
                Text("Cancel")
            }
        }
    }
}

/** The Go tile's dots: the crew who are out, in the crew list's order so they hold still between polls, each in the
 *  colour they have everywhere else. Matches iOS's `goCrewDots`. */
private fun goCrewDots(out: List<CrewOutRunner>, crew: CrewUiState): List<GoCrewDot> {
    val order = crew.members.withIndex().associate { (index, member) -> member.userId to index }
    return out.sortedWith(compareBy<CrewOutRunner> { order[it.userId] ?: Int.MAX_VALUE }.thenBy { it.userId })
        .map { GoCrewDot(initialsFor(it.name), crew.colorFor(it.userId)) }
}
