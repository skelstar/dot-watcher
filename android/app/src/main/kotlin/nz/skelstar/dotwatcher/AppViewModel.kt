package nz.skelstar.dotwatcher

import android.Manifest
import android.app.Application
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.content.ContextCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.blocks.BlocksModel
import nz.skelstar.dotwatcher.casual.CasualModel
import nz.skelstar.dotwatcher.casual.CasualPrefs
import nz.skelstar.dotwatcher.events.EventsModel
import nz.skelstar.dotwatcher.groups.GroupsModel
import nz.skelstar.dotwatcher.groups.GroupOrganiserActions
import nz.skelstar.dotwatcher.groups.GroupAreaActions
import nz.skelstar.dotwatcher.groups.AlertOnJoinActions
import nz.skelstar.dotwatcher.groups.AllowGuestsActions
import nz.skelstar.dotwatcher.groups.GroupShownBy
import nz.skelstar.dotwatcher.groups.shownByChoice
import nz.skelstar.dotwatcher.nearby.EntryCodeActions
import nz.skelstar.dotwatcher.crew.CrewModel
import nz.skelstar.dotwatcher.crew.CrewPrefs
import nz.skelstar.dotwatcher.data.AuthTokenStore
import nz.skelstar.dotwatcher.data.DotWatcherRepository
import nz.skelstar.dotwatcher.data.PaletteStore
import nz.skelstar.dotwatcher.data.ShareChoiceStore
import nz.skelstar.dotwatcher.location.CASUAL_SESSION_ID
import nz.skelstar.dotwatcher.location.Fix
import nz.skelstar.dotwatcher.location.LocationTrackingService
import nz.skelstar.dotwatcher.location.NearbyFixSource
import nz.skelstar.dotwatcher.location.TrackingState
import nz.skelstar.dotwatcher.groups.CreateGroupOutcome
import nz.skelstar.dotwatcher.groups.NewGroupDraft
import nz.skelstar.dotwatcher.groups.RACE_NUMBER_MAX_LENGTH
import nz.skelstar.dotwatcher.groups.RaceEntry
import nz.skelstar.dotwatcher.nearby.NEARBY_DEFAULT_RADIUS_METRES
import nz.skelstar.dotwatcher.nearby.NearbyCreate
import nz.skelstar.dotwatcher.nearby.isUsableForJoinLocation
import nz.skelstar.dotwatcher.network.DotWatcherApiClient
import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.network.NearbyStatus
import nz.skelstar.dotwatcher.network.SessionMembership
import nz.skelstar.dotwatcher.network.errorMessageOrStatus
import nz.skelstar.dotwatcher.network.networkMessage
import nz.skelstar.dotwatcher.network.parsedError
import nz.skelstar.dotwatcher.network.ENTRY_CODE_REASON
import nz.skelstar.dotwatcher.ui.theme.AppearanceMode
import nz.skelstar.dotwatcher.ui.theme.AppearancePrefs
import nz.skelstar.dotwatcher.ui.theme.AppliedSignColors
import nz.skelstar.dotwatcher.location.ServerAlerts
import retrofit2.Response
import java.time.Duration
import java.time.Instant

/** Where the nav graph should route to based on sign-in/session state. */
sealed interface Destination {
    data object Auth : Destination
    /** Signed in, checking the server for a session still active from before the app was
     *  relaunched — shown briefly so the create/join screen doesn't flash first. */
    data object Restoring : Destination
    data object Session : Destination
    /** Asks how long to share this device's own position for, before starting the background tracking
     *  service. Declining leaves the session: there is no view-only map. */
    data class Consent(val membership: SessionMembership) : Destination
    data class Map(val membership: SessionMembership) : Destination

    /** Out casually: the live map with no session behind it. See .ai/plans/casual-tracking.md. */
    data object Casual : Destination
}

sealed interface AuthUiState {
    data object Idle : AuthUiState
    data object Loading : AuthUiState
    data class Error(val message: String) : AuthUiState
}

sealed interface SessionUiState {
    data object Idle : SessionUiState
    data object Loading : SessionUiState
    /** [ended]: the group has ended, so a join sheet offers another code. [canRetry]: the request never reached the
     *  server (no signal, say), so the same tap can try again with what was typed (.ai/plans/scan-and-run.md). */
    data class Error(val message: String, val ended: Boolean = false, val canRetry: Boolean = false) : SessionUiState
}

/** What looking a group up by its code came to (see AppViewModel.lookUpInvite). */
sealed interface InviteLookup {
    /** The group, as the join sheet's group, and the code it was found by. */
    data class Found(val code: String, val event: NearbyEvent) : InviteLookup

    /** [canRetry]: the lookup never reached the server, so Next tries again with the same code. */
    data class Failed(val message: String, val canRetry: Boolean = false) : InviteLookup
}

/**
 * App-scoped state holder for the app's single linear flow (auth -> session -> consent -> map).
 * Owns the repository so screens don't construct their own network stack. Kept as one ViewModel
 * rather than one per screen while the flow is this small; revisit if Milestone 3's fuller
 * session-list UI needs more independent state.
 */
class AppViewModel(application: Application) : AndroidViewModel(application) {
    private companion object {
        val activityScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    }

    private val tokenStore = AuthTokenStore(application)
    private val shareChoices = ShareChoiceStore(application)
    private val api = DotWatcherApiClient.create(BuildConfig.API_BASE_URL, application)
    private val paletteStore = PaletteStore(application)
    val repository = DotWatcherRepository(api, tokenStore, paletteStore)

    /** The last coming-to-front or going-away reported, and for whom, so a rotation doesn't send it again. */
    private var lastAppActivity: Pair<String, String?>? = null

    /** Tells the server the app came to the front or went to the background, for the admin Activity tab: no
     *  other request says so. Fire and forget: no retry, nothing shown. */
    fun reportAppActivity(kind: String) {
        if (!tokenStore.isSignedIn) return
        val activity = kind to tokenStore.userId
        if (activity == lastAppActivity) return
        lastAppActivity = activity
        // Not viewModelScope: leaving with Back clears that before the request is out.
        activityScope.launch { runCatching { repository.reportAppActivity(kind) } }
    }

    /** A tapped server notification's `tap` ("group:{id}", "join:{id}") for the start screen to open; null when
     *  none is waiting. "go_map" doesn't wait here: it goes straight to the Go map. */
    private val _pendingAlertTap = MutableStateFlow<String?>(null)
    val pendingAlertTap: StateFlow<String?> = _pendingAlertTap

    /** A tap on a server notification (see [ServerAlerts]). Reports it, then opens what it points at. */
    fun onServerAlertTap(tap: String?, id: String?) {
        ServerAlerts.attach(getApplication<Application>())
        if (id != null && tokenStore.isSignedIn) ServerAlerts.report(repository, id, "tapped")
        when {
            tap == null -> Unit
            tap == "go_map" -> openGoMapIfTracking()
            else -> {
                // The group and join sheets are on the start screen; tracking carries on.
                showStartScreen()
                _pendingAlertTap.value = tap
            }
        }
    }

    fun onAlertTapHandled() {
        _pendingAlertTap.value = null
    }

    /** Called as the app comes to the front. Applies the palette the last fetch saved straight away, then fetches
     *  the server's current one and applies that too, so a changed palette fades in as soon as it arrives. */
    fun refreshPalette() {
        ServerAlerts.attach(getApplication<Application>())
        AppliedSignColors.palette = paletteStore.current()
        if (!tokenStore.isSignedIn) return
        viewModelScope.launch {
            val emailBefore = repository.needsEmail to repository.email
            runCatching { repository.refreshPalette() }
            // Unchanged (or the request failed) sets an equal value, which redraws nothing.
            AppliedSignColors.palette = paletteStore.current()
            // A link opened in the browser can confirm the email behind the app's back; show it as it now is.
            if (emailBefore != (repository.needsEmail to repository.email)) _accountVersion.value += 1
        }
    }

    /** The signed-in account's crew. Shares this ViewModel's repository and scope rather than being a
     *  second ViewModel, so there is one network stack (see the class note above). */
    val crew = CrewModel(
        repository,
        viewModelScope,
        CrewPrefs(application),
        // Lambdas, not references: nearbyFix is declared further down, so it must be read when called.
        currentFix = { nearbyFix.current() },
        hasLocationPermission = { nearbyFix.hasPermission },
    )

    val blocks = BlocksModel(repository)

    private val appearancePrefs = AppearancePrefs(application)
    // Light only for now: the Appearance picker is hidden and any saved choice is ignored (but kept,
    // so the setting can come back without a migration).
    private val _appearance = MutableStateFlow(AppearanceMode.Light)
    val appearance: StateFlow<AppearanceMode> = _appearance

    fun setAppearance(mode: AppearanceMode) {
        appearancePrefs.mode = mode
        _appearance.value = mode
    }

    /** One-off positions for nearby join; never starts tracking. */
    private val nearbyFix = NearbyFixSource(application)

    /** Public events near the signed-in account: the runs people nearby can join. */
    val events = EventsModel(repository, viewModelScope, nearbyFix::current)

    /** The groups the account is in (see .ai/plans/go-and-groups.md). */
    val groups = GroupsModel(repository, viewModelScope)

    /** Whether the Create dialog can place a nearby run: location allowed, and precise. */
    val hasPreciseLocation: Boolean get() = nearbyFix.hasPreciseLocation

    /** Nearby settings of sessions this device made nearby in this run, as last reported by the server. Only
     *  the creator can Ping or End, and the app leaves old sessions on relaunch, so remembering them here is
     *  enough. */
    private val _nearbyStatuses = MutableStateFlow<Map<String, NearbyStatus>>(emptyMap())
    val nearbyStatuses: StateFlow<Map<String, NearbyStatus>> = _nearbyStatuses

    /** Where the organiser last set each nearby session's join location: the fix this device sent, kept only to
     *  draw the range on the map (the server never returns it). */
    private val _nearbyMeetingPoints = MutableStateFlow<Map<String, Fix>>(emptyMap())
    val nearbyMeetingPoints: StateFlow<Map<String, Fix>> = _nearbyMeetingPoints

    /** Casual tracking: start tracking without creating or joining a session. */
    val casual = CasualModel(repository, viewModelScope, CasualPrefs(application))

    private val _destination = MutableStateFlow<Destination>(
        if (tokenStore.isSignedIn) Destination.Restoring else Destination.Auth
    )
    val destination: StateFlow<Destination> = _destination

    private val _authState = MutableStateFlow<AuthUiState>(AuthUiState.Idle)
    val authState: StateFlow<AuthUiState> = _authState

    private val _sessionState = MutableStateFlow<SessionUiState>(SessionUiState.Idle)
    val sessionState: StateFlow<SessionUiState> = _sessionState

    init {
        if (tokenStore.isSignedIn) {
            restoreActiveSession()
        }
    }

    /**
     * [_destination] is in-memory only, so a relaunch (Back out of the app, or the OS killing the
     * process) would otherwise land a runner on create/join while still a member server-side — and,
     * if sharing was running in the foreground service, with no Stop button. Mirrors iOS's
     * `loadSessions()` picking the first active membership. A failed load falls back to the
     * create/join screen.
     */
    /** Sharing in the background needs foreground *and* background location; without them the
     *  consent screen (which explains how to grant it) is the right place to land. */
    private fun hasLocationPermissionsForSharing(): Boolean {
        val app = getApplication<Application>()
        fun granted(permission: String) =
            ContextCompat.checkSelfPermission(app, permission) == PackageManager.PERMISSION_GRANTED
        val foreground = granted(Manifest.permission.ACCESS_FINE_LOCATION) ||
            granted(Manifest.permission.ACCESS_COARSE_LOCATION)
        val background = Build.VERSION.SDK_INT < Build.VERSION_CODES.Q ||
            granted(Manifest.permission.ACCESS_BACKGROUND_LOCATION)
        return foreground && background
    }

    private fun restoreActiveSession() {
        viewModelScope.launch {
            // Out casually, with the service still running or a share that has not run out: carry
            // on, don't ask. (Casual has no membership, so the session restore below can't see it.)
            if (restoreCasual()) return@launch

            val memberships = runCatching { repository.getMySessions() }
                .getOrNull()
                ?.takeIf { it.isSuccessful }
                ?.body()
                .orEmpty()

            // Don't clobber a navigation the user made while this was in flight.
            if (_destination.value != Destination.Restoring) return@launch

            val decision = decideRestore(
                memberships = memberships,
                tracking = LocationTrackingService.state.value as? TrackingState.Tracking,
                choice = shareChoices.read(),
                now = Instant.now(),
                canResumeSharing = hasLocationPermissionsForSharing(),
            )
            _destination.value = when (decision) {
                RestoreDecision.CreateOrJoin -> Destination.Session
                is RestoreDecision.Map -> Destination.Map(decision.membership)
                is RestoreDecision.ResumeSharing -> {
                    // They already chose how long to share and it hasn't run out: carry on, don't ask.
                    LocationTrackingService.start(
                        getApplication(),
                        decision.membership.sessionId,
                        decision.remaining,
                        decision.total,
                    )
                    Destination.Map(decision.membership)
                }
            }
        }
    }

    /** A tap on a crew-out alert: back to the Go map if a Go run is still being tracked. While restoring, the
     *  restore lands there by itself. */
    fun openGoMapIfTracking() {
        val tracking = LocationTrackingService.state.value as? TrackingState.Tracking ?: return
        if (tracking.sessionId == CASUAL_SESSION_ID && _destination.value != Destination.Restoring) {
            _destination.value = Destination.Casual
        }
    }

    /** True if the app landed on the casual map. */
    private suspend fun restoreCasual(): Boolean {
        val tracking = LocationTrackingService.state.value as? TrackingState.Tracking
        if (tracking?.sessionId == CASUAL_SESSION_ID) {
            if (_destination.value == Destination.Restoring) _destination.value = Destination.Casual
            return true
        }
        val choice = shareChoices.read() as? ShareChoiceStore.Choice.Sharing ?: return false
        val now = Instant.now()
        if (choice.sessionId != CASUAL_SESSION_ID || !choice.expiresAt.isAfter(now) || !hasLocationPermissionsForSharing()) {
            return false
        }
        // Starting again is idempotent on the server: it continues this run if it is still open.
        val started = runCatching { repository.casualStart() }.getOrNull()
        if (started == null || !started.isSuccessful || _destination.value != Destination.Restoring) return false
        LocationTrackingService.start(
            getApplication(),
            CASUAL_SESSION_ID,
            Duration.between(now, choice.expiresAt),
            maxOf(choice.totalDuration, Duration.between(now, choice.expiresAt)),
        )
        _destination.value = Destination.Casual
        return true
    }

    /** True while this device is out on a Go (casual) run, whichever screen is showing. */
    val isOutCasually: Boolean
        get() = (LocationTrackingService.state.value as? TrackingState.Tracking)?.sessionId == CASUAL_SESSION_ID

    /** "‹ Home" on the Go map: the start screen, with tracking carrying on (to join a group while out). */
    fun showStartScreen() {
        if (_destination.value == Destination.Casual) _destination.value = Destination.Session
    }

    /** "Back to the map" on the start screen while out. */
    fun backToCasualMap() {
        if (isOutCasually) _destination.value = Destination.Casual
    }

    /** The organiser reads their group's entry code. Null with words for the person when it couldn't be read. */
    suspend fun loadEntryCode(sessionId: String): Result<String?> {
        val response = runCatching { repository.getEntryCode(sessionId) }.getOrElse { return Result.failure(it) }
        val body = response.body()
        return if (response.isSuccessful && body != null) Result.success(body.entryCode)
        else Result.failure(IllegalStateException(response.errorMessageOrStatus()))
    }

    /** The organiser's "Get a notification when someone joins (in app)" for their group; null when it couldn't be read. */
    private suspend fun loadAlertOnJoin(sessionId: String): Boolean? =
        runCatching { repository.getAlertOnJoin(sessionId) }.getOrNull()?.takeIf { it.isSuccessful }?.body()?.enabled

    /** Turns "Get a notification when someone joins (in app)" on or off. The setting now, or null when the server refused. */
    private suspend fun changeAlertOnJoin(sessionId: String, enabled: Boolean): Boolean? =
        runCatching { repository.setAlertOnJoin(sessionId, enabled) }.getOrNull()?.takeIf { it.isSuccessful }?.body()?.enabled

    /** The organiser's "Let people without an account join" for their group; null when it couldn't be read. */
    private suspend fun loadAllowGuests(sessionId: String): Boolean? =
        runCatching { repository.getAllowGuests(sessionId) }.getOrNull()?.takeIf { it.isSuccessful }?.body()?.enabled

    /** Lets people without an account join, or stops it. The setting now, or null when the server refused. */
    private suspend fun changeAllowGuests(sessionId: String, enabled: Boolean): Boolean? =
        runCatching { repository.setAllowGuests(sessionId, enabled) }.getOrNull()?.takeIf { it.isSuccessful }?.body()?.enabled

    /** The organiser sets, changes or (null) clears their group's entry code. Returns words for the person. */
    suspend fun changeEntryCode(sessionId: String, code: String?): String {
        val result = runCatching { repository.setEntryCode(sessionId, code) }
        val response = result.getOrElse { return it.networkMessage() }
        return when {
            response.isSuccessful -> if (code == null) "Anyone nearby can join now" else "Code changed to ${code.uppercase()}"
            response.code() == 410 -> "This session has ended."
            else -> response.errorMessageOrStatus()
        }
    }

    /** Holding Go, then Go on "Before you go": start the casual run on the server, then the
     *  tracking service, then show the map. A failure stays on the start screen with the reason. */
    fun startCasual(duration: Duration) {
        viewModelScope.launch {
            _sessionState.value = SessionUiState.Loading
            val result = runCatching { repository.casualStart() }
            val response = result.getOrNull()
            val started = response?.body()
            if (response != null && response.isSuccessful && started != null) {
                LocationTrackingService.start(getApplication(), started.sessionId, duration)
                _sessionState.value = SessionUiState.Idle
                _destination.value = Destination.Casual
            } else {
                _sessionState.value = SessionUiState.Error(
                    response?.errorMessageOrStatus() ?: (result.exceptionOrNull()?.networkMessage() ?: "Network error.")
                )
            }
        }
    }

    /** Ends the casual run: stops the service at once, tells the server (which takes the person off
     *  everyone's map), and returns to the start screen. */
    fun stopCasual() {
        LocationTrackingService.stop(getApplication())
        shareChoices.clear()
        _sessionState.value = SessionUiState.Idle
        _destination.value = Destination.Session
        viewModelScope.launch {
            runCatching { repository.casualStop() }
            casual.refresh()
        }
    }

    fun register(username: String, password: String, displayName: String) {
        viewModelScope.launch {
            _authState.value = AuthUiState.Loading
            val response = runCatching { repository.register(username, password, displayName) }
            _authState.value = handleAuthResult(response)
        }
    }

    fun login(username: String, password: String) {
        viewModelScope.launch {
            _authState.value = AuthUiState.Loading
            val response = runCatching { repository.login(username, password) }
            _authState.value = handleAuthResult(response, wrongCredentialsMessage = "Wrong username or password.")
        }
    }

    /** [wrongCredentialsMessage] replaces the server's reply to a failed sign-in: it answers a bad login with a
     *  bare 401 on purpose (it never says whether the username or the password was wrong). */
    private fun handleAuthResult(result: Result<Response<Unit>>, wrongCredentialsMessage: String? = null): AuthUiState {
        val response = result.getOrElse {
            return AuthUiState.Error(it.networkMessage())
        }
        return if (response.isSuccessful) {
            _destination.value = Destination.Session
            // A crew link opened before sign-in is handled now, as session invite links are.
            crew.consumePendingLink()
            AuthUiState.Idle
        } else {
            AuthUiState.Error(
                if (response.code() == 401 && wrongCredentialsMessage != null) wrongCredentialsMessage
                else response.errorMessageOrStatus()
            )
        }
    }

    /** The create/join screen's refresh button: re-checks for an active membership (e.g. one made
     *  from another device) and moves into it, otherwise lands back on create/join. */
    fun refresh() {
        _destination.value = Destination.Restoring
        restoreActiveSession()
        crew.refresh()
    }

    /** A crew link (https://…/crew/{CODE}) was opened: from a tap, or from the camera app scanning a
     *  QR code. Never adds anyone by itself; it only leads to the "Add X to your crew?" confirmation. */
    fun onCrewLink(code: String) = crew.onLink(code, signedIn = tokenStore.isSignedIn)

    /** A group's join link, waiting to open its join sheet (.ai/plans/scan-and-run.md, step 5): looked up on the sign-in
     *  screen for a guest, or on the start screen once signed in. Kept until a screen has handled it. */
    private val _pendingJoinCode = MutableStateFlow<String?>(null)
    val pendingJoinCode: StateFlow<String?> = _pendingJoinCode

    fun onJoinLink(code: String) {
        _pendingJoinCode.value = code
    }

    fun consumeJoinLink() {
        _pendingJoinCode.value = null
    }

    /** Creates the group the New group sheet describes ([draft]). The sheet stays open and shows what came of it,
     *  as iOS's `noSessionCreateSession`. No displayName: the server defaults to the account's own. */
    suspend fun createGroup(draft: NewGroupDraft): CreateGroupOutcome {
        // Shown nearby, the organiser's position becomes the first join location, so a usable fix comes first.
        var nearbyCreate: NearbyCreate? = null
        val nearby = draft.nearby
        if (nearby != null) {
            val fix = nearbyFix.current()
            if (fix == null || !fix.isUsableForJoinLocation()) {
                return CreateGroupOutcome.Failed(
                    if (nearbyFix.hasPreciseLocation) {
                        "Couldn't get an accurate location, so the group can't be shown nearby. " +
                            "Try again with a clear view of the sky."
                    } else {
                        "Turn on precise location for Dot Watcher in Settings to show a group nearby."
                    }
                )
            }
            nearbyCreate = NearbyCreate(nearby.radiusMeters, fix)
        }

        val response = runCatching {
            repository.createSession(
                draft.name.trim(),
                displayName = repository.displayName,
                nearby = nearbyCreate,
                entryCode = nearby?.entryCodeToSend,
                alertOnJoin = draft.alertOnJoin,
                maxLengthHours = draft.lengthHours,
                rule = draft.rule,
                shownBy = draft.shownBy,
                allowGuests = draft.allowGuests,
            )
        }.getOrElse { return CreateGroupOutcome.Failed(it.networkMessage()) }

        if (response.code() == 409) {
            val error = response.parsedError()
            val activeId = error?.sessionId ?: return CreateGroupOutcome.Failed(error?.error ?: "Request failed (409).")
            return CreateGroupOutcome.AlreadyHasGroup(activeId)
        }
        val membership = response.body()
        if (!response.isSuccessful || membership == null) {
            return CreateGroupOutcome.Failed(response.errorMessageOrStatus())
        }
        if (nearbyCreate != null) {
            setNearbyStatus(membership.sessionId, NearbyStatus(nearby = true, radiusMeters = nearbyCreate.radiusMeters))
            _nearbyMeetingPoints.update { it + (membership.sessionId to nearbyCreate.fix) }
        }
        groups.refresh()
        events.refresh()
        return CreateGroupOutcome.Created(membership)
    }

    /** The organiser chose to end the group that was in the way, then create this one. */
    suspend fun endGroupThenCreate(sessionId: String, draft: NewGroupDraft): CreateGroupOutcome {
        val result = runCatching { repository.endSession(sessionId) }
        val response = result.getOrNull()
        if (response == null || !response.isSuccessful) {
            return CreateGroupOutcome.Failed(
                response?.errorMessageOrStatus() ?: (result.exceptionOrNull()?.networkMessage() ?: "Network error.")
            )
        }
        return createGroup(draft)
    }

    /**
     * Joins a run from the nearby list. The server re-checks the position, and every refusal is the same 404,
     * except a missing or wrong [entryCode] (a 403 the sheet shows next to the code field).
     *
     * Joining doesn't start tracking in the session: the person stays on the start screen and the group sees
     * them by name once they press Go.
     */
    fun joinNearby(sessionId: String, entryCode: String? = null, entry: RaceEntry? = null) {
        viewModelScope.launch {
            _sessionState.value = SessionUiState.Loading
            val fix = nearbyFix.current()
            if (fix == null) {
                _sessionState.value = SessionUiState.Error(
                    "Couldn't get your location. Check that Location is allowed for Dot Watcher and try again."
                )
                return@launch
            }
            val result = runCatching {
                repository.joinNearbySession(
                    sessionId, fix, displayName = repository.displayName, entryCode = entryCode, entry = entry)
            }
            val response = result.getOrNull()
            _sessionState.value = raceNumberRefusal(response) ?: when (response?.code()) {
                // One answer for every refusal, by design: too far, ended, switched off or gone.
                404 -> SessionUiState.Error("You can't join this run from here. Move closer to the start and try again.")
                429 -> SessionUiState.Error("Too many attempts. Try again in a little while.")
                403 -> {
                    val error = response.parsedError()
                    when {
                        error?.reason != ENTRY_CODE_REASON -> SessionUiState.Error(error?.error ?: "You can't join this run.")
                        entryCode.isNullOrBlank() -> SessionUiState.Error("Enter the code the organiser gave you.")
                        else -> SessionUiState.Error(error?.error ?: "That code doesn't match. Check with the organiser.")
                    }
                }
                else -> if (response?.isSuccessful == true) {
                    groups.refreshNow()
                    events.refresh()
                    // Joined while out: straight back to the Go map, where the group now sees them.
                    if (isOutCasually) _destination.value = Destination.Casual
                    SessionUiState.Idle
                } else {
                    handleSessionResult(result)
                }
            }
        }
    }

    private fun setNearbyStatus(sessionId: String, status: NearbyStatus) {
        _nearbyStatuses.update { it + (sessionId to status) }
    }

    /** The organiser's Ping: takes a fresh fix and makes it the session's join location. [radiusMeters] null
     *  keeps the session's current range. Returns words for the person, whether it worked or not. */
    suspend fun pingJoinLocation(sessionId: String, radiusMeters: Int? = null): String {
        val fix = nearbyFix.current()
        if (fix == null || !fix.isUsableForJoinLocation()) {
            return "Couldn't get an accurate location. Try again with a clear view of the sky."
        }
        val radius = radiusMeters ?: _nearbyStatuses.value[sessionId]?.radiusMeters ?: NEARBY_DEFAULT_RADIUS_METRES
        return updateNearby(sessionId, fix, enabled = true, radiusMeters = radius, done = "Join location set")
    }

    /** Stops the session being shown nearby; members stay. */
    suspend fun stopShowingNearby(sessionId: String): String =
        updateNearby(sessionId, fix = null, enabled = false, radiusMeters = null, done = "No longer shown nearby")

    private suspend fun updateNearby(
        sessionId: String,
        fix: Fix?,
        enabled: Boolean?,
        radiusMeters: Int?,
        done: String,
    ): String {
        val result = runCatching { repository.updateNearby(sessionId, fix, enabled, radiusMeters) }
        val response = result.getOrElse { return it.networkMessage() }
        val status = response.body()
        return when {
            response.isSuccessful && status != null -> {
                setNearbyStatus(sessionId, status)
                if (fix != null) _nearbyMeetingPoints.update { it + (sessionId to fix) }
                done
            }
            response.code() == 410 -> "This session has ended."
            else -> response.errorMessageOrStatus()
        }
    }

    /** Ends the session for everyone (owner only), then returns to the start screen. Null on success;
     *  otherwise words for what went wrong, and the person stays on the map. */
    suspend fun endSession(membership: SessionMembership): String? {
        val result = runCatching { repository.endSession(membership.sessionId) }
        val response = result.getOrElse { return it.networkMessage() }
        if (!response.isSuccessful) return response.errorMessageOrStatus()
        LocationTrackingService.stop(getApplication())
        shareChoices.clear()
        _nearbyStatuses.update { it - membership.sessionId }
        _nearbyMeetingPoints.update { it - membership.sessionId }
        _sessionState.value = SessionUiState.Idle
        _destination.value = Destination.Session
        return null
    }

    /** Groups: the organiser's Ping from their group's card. Keeps the range they chose; needs no tracking. */
    suspend fun pingGroup(sessionId: String): String {
        val fix = nearbyFix.current()
        if (fix == null || !fix.isUsableForJoinLocation()) {
            return "Couldn't get an accurate location. Try again with a clear view of the sky."
        }
        return updateNearby(sessionId, fix, enabled = true, radiusMeters = null, done = "Join location set here")
    }

    /** Groups: the organiser puts the join location at a point chosen on the map (the crosshair) rather than
     *  where they are. Sent without an accuracy: the point is exact. Keeps the range they chose. Null when it's
     *  set, otherwise words for what went wrong. */
    suspend fun setGroupJoinLocation(sessionId: String, latitude: Double, longitude: Double): String? {
        val done = "Join location set"
        val words = updateNearby(
            sessionId,
            Fix(latitude, longitude, accuracyMetres = null),
            enabled = true,
            radiusMeters = null,
            done = done,
        )
        return words.takeUnless { it == done }
    }

    /** Groups: the organiser ends their group for everyone. Unlike [endSession], a Go run carries on. Null on
     *  success, otherwise words for the person. */
    suspend fun endGroup(sessionId: String): String? {
        val result = runCatching { repository.endSession(sessionId) }
        val response = result.getOrElse { return it.networkMessage() }
        if (!response.isSuccessful) return response.errorMessageOrStatus()
        _nearbyStatuses.update { it - sessionId }
        _nearbyMeetingPoints.update { it - sessionId }
        groups.refreshNow()
        events.refresh()
        return null
    }

    /** The organiser's controls for their own group, on its start-screen card. */
    fun organiserActions(group: SessionMembership): GroupOrganiserActions = GroupOrganiserActions(
        ping = if (group.nearby == true) ({ pingGroup(group.sessionId) }) else null,
        entryCode = if (group.nearby == true) {
            EntryCodeActions(
                load = { loadEntryCode(group.sessionId) },
                change = { code -> changeEntryCode(group.sessionId, code) },
            )
        } else {
            null
        },
        end = { endGroup(group.sessionId) },
        alertOnJoin = AlertOnJoinActions(
            load = { loadAlertOnJoin(group.sessionId) },
            change = { enabled -> changeAlertOnJoin(group.sessionId, enabled) },
        ),
        // A group shown by number is a race, set up by an admin: guests are already in or out of it.
        allowGuests = if (group.shownByChoice != GroupShownBy.Number) {
            AllowGuestsActions(
                load = { loadAllowGuests(group.sessionId) },
                change = { enabled -> changeAllowGuests(group.sessionId, enabled) },
            )
        } else {
            null
        },
        setJoinLocationAt = if (group.nearby == true) {
            { latitude, longitude -> setGroupJoinLocation(group.sessionId, latitude, longitude) }
        } else {
            null
        },
        joinLocation = _nearbyMeetingPoints.value[group.sessionId],
        radiusMeters = _nearbyStatuses.value[group.sessionId]?.radiusMeters ?: group.nearbyRadiusMeters ?: NEARBY_DEFAULT_RADIUS_METRES,
        currentPosition = { nearbyFix.current() },
        area = if (group.nearby == true) {
            GroupAreaActions(
                radiusMeters = _nearbyStatuses.map { statuses ->
                    statuses[group.sessionId]?.radiusMeters ?: group.nearbyRadiusMeters ?: NEARBY_DEFAULT_RADIUS_METRES
                },
                joinLocation = _nearbyMeetingPoints.map { it[group.sessionId] },
                change = { radius -> setGroupRadius(group.sessionId, radius) },
            )
        } else {
            null
        },
    )

    /** Groups: the organiser changes the join area's size from their group's card. The join location stays where
     *  it is, so this needs no fix. */
    suspend fun setGroupRadius(sessionId: String, radiusMeters: Int): String =
        updateNearby(sessionId, fix = null, enabled = null, radiusMeters = radiusMeters, done = "Area set to $radiusMeters m")

    /** Where the person is now, for the Create dialog's map of the join area; null without a fix. */
    suspend fun previewFix(): Fix? = nearbyFix.current()

    /** Joins by invite code, from the join sheet the code opened (see [lookUpInvite]). */
    fun joinSession(inviteCode: String, entry: RaceEntry? = null) {
        viewModelScope.launch {
            _sessionState.value = SessionUiState.Loading
            val result = runCatching {
                repository.joinSession(inviteCode, displayName = repository.displayName, entry = entry)
            }
            val response = result.getOrNull()
            _sessionState.value = raceNumberRefusal(response) ?: when (response?.code()) {
                404 -> SessionUiState.Error("There's no group with that code. Check it with the organiser.")
                410 -> SessionUiState.Error("This group has ended.", ended = true)
                else -> handleSessionResult(result)
            }
        }
    }

    /** Clears a join sheet's last error, for a sheet opening afresh. */
    fun clearSessionError() {
        if (_sessionState.value is SessionUiState.Error) _sessionState.value = SessionUiState.Idle
    }

    /**
     * Looks a group up by the code typed, before joining, so the join sheet can say who will see the joiner and ask
     * for a number when the group shows people by number (.ai/plans/scan-and-run.md, "One join for everyone").
     */
    suspend fun lookUpInvite(code: String): InviteLookup = lookUpCode(code, asGuest = false)

    /** The sign-in screen's "Join with a code": as [lookUpInvite], and the group must take guests. */
    suspend fun lookUpRaceAsGuest(code: String): InviteLookup = lookUpCode(code, asGuest = true)

    private suspend fun lookUpCode(code: String, asGuest: Boolean): InviteLookup {
        val cleaned = code.trim().uppercase()
        val response = runCatching { repository.getInviteDetails(cleaned) }
            .getOrElse { return InviteLookup.Failed(it.networkMessage(), canRetry = true) }
        val details = response.body()
        return when {
            response.code() == 404 -> InviteLookup.Failed("There's no group with that code. Check it with the organiser.")
            !response.isSuccessful || details == null -> InviteLookup.Failed(response.errorMessageOrStatus())
            !details.canJoin -> InviteLookup.Failed(
                "That code is for watching on the web. To join, use the code on the poster or from the organiser."
            )
            details.ended -> InviteLookup.Failed("That group has ended.")
            asGuest && !details.allowGuests -> InviteLookup.Failed(
                "This group needs an account. Sign in or create one below, then join with the code."
            )
            else -> {
                clearSessionError()
                InviteLookup.Found(cleaned, details.asEvent(cleaned))
            }
        }
    }

    /**
     * Joins a race without an account, from the sign-in screen (.ai/plans/scan-and-run.md): the server makes a guest
     * account and joins, and the app signs in with it and moves on to the start screen. What went wrong shows on the
     * join sheet. [requestId] is the sheet's, kept for its retries.
     */
    fun joinAsGuest(inviteCode: String, requestId: String, initials: String?, entry: RaceEntry?) {
        viewModelScope.launch {
            _sessionState.value = SessionUiState.Loading
            val result = runCatching { repository.joinAsGuest(inviteCode, requestId, initials, entry) }
            val response = result.getOrElse {
                _sessionState.value = SessionUiState.Error(it.networkMessage(), canRetry = true)
                return@launch
            }
            _sessionState.value = raceNumberRefusal(response) ?: when {
                response.isSuccessful -> {
                    _destination.value = Destination.Session
                    crew.consumePendingLink()
                    groups.refreshNow()
                    events.refresh()
                    SessionUiState.Idle
                }
                response.code() == 404 -> SessionUiState.Error("There's no group with that code. Check it with the organiser.")
                response.code() == 410 -> SessionUiState.Error("This group has ended.", ended = true)
                else -> SessionUiState.Error(response.errorMessageOrStatus())
            }
        }
    }

    /** A group shown by number refusing the number given: taken (409) or not a number it takes (400). */
    private fun raceNumberRefusal(response: Response<*>?): SessionUiState.Error? {
        val error = response?.parsedError()
        return when {
            response?.code() == 409 ->
                SessionUiState.Error(error?.error ?: "Someone in this group already has that number. Check it, or ask the organiser.")
            response?.code() == 400 && error?.reason?.startsWith("number_") == true ->
                SessionUiState.Error(error.error ?: "Check your number: 1 to $RACE_NUMBER_MAX_LENGTH letters or numbers.")
            else -> null
        }
    }

    /**
     * After creating or joining a session, which is a group: nothing starts, the person stays on the start
     * screen (or goes back to the Go map if out), and the group's card there carries on from it.
     */
    private fun handleSessionResult(
        result: Result<Response<SessionMembership>>,
        onSuccess: (SessionMembership) -> Unit = {},
    ): SessionUiState {
        val response = result.getOrElse {
            return SessionUiState.Error(it.networkMessage(), canRetry = true)
        }
        val membership = response.body()
        return if (response.isSuccessful && membership != null) {
            onSuccess(membership)
            groups.refresh()
            events.refresh()
            if (isOutCasually) _destination.value = Destination.Casual
            SessionUiState.Idle
        } else {
            SessionUiState.Error(response.errorMessageOrStatus())
        }
    }

    fun startSharing(membership: SessionMembership, duration: Duration) {
        // The service tracks one thing at a time. Starting a session replaces a casual run, so end
        // that one properly rather than leaving it open on the server.
        if ((LocationTrackingService.state.value as? TrackingState.Tracking)?.sessionId == CASUAL_SESSION_ID) {
            viewModelScope.launch { runCatching { repository.casualStop() } }
        }
        LocationTrackingService.start(getApplication(), membership.sessionId, duration)
        _destination.value = Destination.Map(membership)
    }

    /** "Don't share" leaves the session and returns to the create/join screen: there is no view-only map. */
    fun declineSharing(membership: SessionMembership) = leaveSession(membership)

    /** Leaves [membership]'s session for real ([DELETE /me/sessions/{sessionId}/membership] —
     *  matches iOS's `leaveSession(sessionId:)`) and returns to the create/join screen. Stops
     *  tracking first if active, mirroring iOS's `leaveOrDeleteSession` calling `location.stop()`
     *  before the network call. The caller (UI) is responsible for confirming with the runner
     *  first — this performs the leave unconditionally once called. */
    fun leaveSession(membership: SessionMembership) {
        LocationTrackingService.stop(getApplication())
        shareChoices.clear()
        viewModelScope.launch {
            runCatching { repository.leaveSession(membership.sessionId) }
            _nearbyStatuses.update { it - membership.sessionId }
        _nearbyMeetingPoints.update { it - membership.sessionId }
            _sessionState.value = SessionUiState.Idle
            _destination.value = Destination.Session
        }
    }

    /** Who is signed in, for the account sheet. [username] is null for a sign-in that predates it
     *  being stored. */
    val account: AccountInfo
        get() = AccountInfo(
            repository.username, repository.displayName.orEmpty(), isGuest = repository.isGuest,
            needsEmail = repository.needsEmail, email = repository.email,
        )

    fun setInitials(initials: String) = repository.setDisplayName(initials)

    /**
     * "Forgot your password?" (.ai/plans/password-reset.md): the server emails a reset link to a confirmed address and
     * answers the same whether or not an account has it. [onDone] gets null once it's been asked, else words for what
     * went wrong. The link opens the web page, where the new password is chosen.
     */
    fun requestPasswordReset(email: String, onDone: (String?) -> Unit) {
        viewModelScope.launch {
            val result = runCatching { repository.requestPasswordReset(email.trim()) }
            val response = result.getOrElse {
                onDone(it.networkMessage())
                return@launch
            }
            onDone(if (response.isSuccessful) null else response.errorMessageOrStatus())
        }
    }

    /**
     * Adds an email address to the account and has the server send the link that confirms it. [onDone] gets null on
     * success, else words for what went wrong.
     */
    fun addEmail(email: String, onDone: (String?) -> Unit) {
        viewModelScope.launch {
            val result = runCatching { repository.addEmail(email.trim()) }
            val response = result.getOrElse {
                onDone(it.networkMessage())
                return@launch
            }
            if (response.isSuccessful) {
                _accountVersion.value += 1
                onDone(null)
            } else {
                onDone(response.errorMessageOrStatus())
            }
        }
    }

    /** Changes when the account itself changes without a new screen (a guest making a full account), so screens that
     *  show [account] read it again. */
    private val _accountVersion = MutableStateFlow(0)
    val accountVersion: StateFlow<Int> = _accountVersion

    /**
     * A guest makes a full account (.ai/plans/scan-and-run.md, step 6): the same account, now with an email, a password
     * and initials, so their group stays theirs and nothing is deleted. [onDone] gets null on success, else words.
     */
    fun makeAccount(username: String, password: String, initials: String, onDone: (String?) -> Unit) {
        viewModelScope.launch {
            val result = runCatching { repository.makeAccount(username.trim(), password, initials) }
            val response = result.getOrElse {
                onDone(it.networkMessage())
                return@launch
            }
            if (response.isSuccessful) {
                _accountVersion.value += 1
                crew.refresh()
                groups.refresh()
                onDone(null)
            } else {
                onDone(if (response.code() == 409) "That email already has an account." else response.errorMessageOrStatus())
            }
        }
    }

    /** Deletes the account for good (after the UI has confirmed). On success this signs out and
     *  lands on the auth screen; on failure the runner stays signed in and [onError] says why. */
    fun deleteAccount(onError: (String) -> Unit) {
        viewModelScope.launch {
            val result = runCatching { repository.deleteAccount() }
            val response = result.getOrNull()
            when {
                response != null && response.isSuccessful -> {
                    LocationTrackingService.stop(getApplication())
                    shareChoices.clear()
                    crew.clear()
                    casual.clear()
                    events.clear()
                    groups.clear()
                    _nearbyStatuses.value = emptyMap()
        _nearbyMeetingPoints.value = emptyMap()
                    _destination.value = Destination.Auth
                }
                response != null -> onError(response.errorMessageOrStatus())
                else -> onError(result.exceptionOrNull()?.networkMessage() ?: "Network error.")
            }
        }
    }

    fun signOut() {
        val wasCasual = (LocationTrackingService.state.value as? TrackingState.Tracking)?.sessionId == CASUAL_SESSION_ID
        LocationTrackingService.stop(getApplication())
        shareChoices.clear()
        crew.clear()
        casual.clear()
        events.clear()
        groups.clear()
        _nearbyStatuses.value = emptyMap()
        _nearbyMeetingPoints.value = emptyMap()
        viewModelScope.launch {
            // Take the person off the map before the token goes; the server would only drop them
            // after its stale timeout otherwise.
            if (wasCasual) runCatching { repository.casualStop() }
            repository.logout()
            _destination.value = Destination.Auth
        }
    }
}

/** The signed-in account as shown in the account sheet. */
/** Who is signed in. [isGuest]: a guest account, made by joining a race without signing up (.ai/plans/scan-and-run.md). */
data class AccountInfo(
    val username: String?,
    val displayName: String,
    val isGuest: Boolean = false,
    /** A full account without a confirmed email, so it can't reset its password (.ai/plans/password-reset.md). */
    val needsEmail: Boolean = false,
    /** The address on file, confirmed or not; null when none. */
    val email: String? = null,
)
