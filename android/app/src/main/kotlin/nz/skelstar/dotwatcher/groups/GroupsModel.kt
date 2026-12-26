package nz.skelstar.dotwatcher.groups

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import nz.skelstar.dotwatcher.location.Fix
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.data.DotWatcherRepository
import nz.skelstar.dotwatcher.nearby.NEARBY_DEFAULT_RADIUS_METRES
import nz.skelstar.dotwatcher.nearby.EntryCodeActions
import nz.skelstar.dotwatcher.network.SessionMembership

// Groups (see .ai/plans/go-and-groups.md, step 2): joining a nearby session doesn't start tracking
// in it. You join, stay on the start screen, and press Go as usual; everyone
// in the group then sees you by name on the Go map (the server does that, step 1). Until then nobody does.

/** The small line at the top of the start screen's group sign: "GROUP JOINED" for one group someone else organised
 *  (.ai/plans/scan-and-run.md), "GROUP" for your own, or how many. Matches iOS's `groupSignHeader`. */
fun groupSignHeader(count: Int, joined: Boolean = false): String = when {
    count > 1 -> "$count GROUPS"
    joined -> "GROUP JOINED"
    else -> "GROUP"
}

/** The line under a group's name on the group sign: whose it is ("Yours", "Kiri's", or "Joined" when an older
 *  server doesn't name the organiser), the joiner's number in a group shown by number (.ai/plans/scan-and-run.md),
 *  and when it ends ([endsWords], from [groupEndWords]; null shows no time). Matches iOS's `groupSignLine`. */
fun groupSignLine(group: SessionMembership, endsWords: String?): String {
    val organiser = group.ownerDisplayName?.trim().orEmpty()
    val whose = when {
        group.isOwner -> "Yours"
        organiser.isEmpty() -> "Joined"
        else -> "$organiser's"
    }
    val number = group.raceNumber?.takeIf { it.isNotBlank() }?.let { " · Number $it" }.orEmpty()
    return whose + number + (endsWords?.let { " · ends $it" }.orEmpty())
}

/** What the organiser can do from their own group's card on the start screen (the session map isn't used for a
 *  group). Each returns words for the person, or null on success for [end]. */
class GroupOrganiserActions(
    /** Moves the join location to here; null when the group isn't shown nearby. */
    val ping: (suspend () -> String)?,
    /** The entry code; null when the group isn't shown nearby (codes only apply to nearby joins). */
    val entryCode: EntryCodeActions?,
    /** Ends the group for everyone. */
    val end: suspend () -> String?,
    /** Moves the join location to a point chosen on the map (the crosshair), not where the phone is; null when
     *  the group isn't shown nearby. Null when it's set, otherwise words for what went wrong. */
    val setJoinLocationAt: (suspend (latitude: Double, longitude: Double) -> String?)? = null,
    /** The join location as this phone knows it (set from here, or created here); null when it doesn't. Where
     *  "Choose on map" opens. */
    val joinLocation: Fix? = null,
    /** The group's join range, for the ring around the crosshair. */
    val radiusMeters: Int = NEARBY_DEFAULT_RADIUS_METRES,
    /** The phone's position now, for "Choose on map" when [joinLocation] is unknown. */
    val currentPosition: suspend () -> Fix? = { null },
    /** The join area's size; null when the group isn't shown nearby. */
    val area: GroupAreaActions? = null,
    /** "Get a notification when someone joins (in app)"; null hides the switch. */
    val alertOnJoin: AlertOnJoinActions? = null,
    /** "Let people without an account join"; null hides the switch (a group shown by number, or an older server). */
    val allowGuests: AllowGuestsActions? = null,
)

/** The organiser's "Get a notification when someone joins (in app)" for their group. */
class AlertOnJoinActions(
    /** The setting now; null when it couldn't be read (an older server), which hides the switch. */
    val load: suspend () -> Boolean?,
    /** Sets it. The setting now, or null when the server refused. */
    val change: suspend (enabled: Boolean) -> Boolean?,
)

/** The organiser's "Let people without an account join" for their group. */
class AllowGuestsActions(
    /** The setting now; null when it couldn't be read (an older server, or a group shown by number), which hides the switch. */
    val load: suspend () -> Boolean?,
    /** Sets it. The setting now, or null when the server refused. */
    val change: suspend (enabled: Boolean) -> Boolean?,
)

/** The organiser changes how big their group's join area is. The join location stays where it is. */
class GroupAreaActions(
    /** The size now, in metres, as the server last said. */
    val radiusMeters: Flow<Int>,
    /** Where the join location is, when this phone set it (by creating the group or Ping here); null otherwise. */
    val joinLocation: Flow<Fix?>,
    /** Sets a new size. Returns words for the person. */
    val change: suspend (radiusMeters: Int) -> String,
)

data class GroupsUiState(
    /** The groups the person is in, newest first, as the server lists them. */
    val joined: List<SessionMembership> = emptyList(),
    /** Words for the person when leaving went wrong; null otherwise. */
    val error: String? = null,
    /** The list has come from the server at least once, so an empty [joined] really means no groups. */
    val loaded: Boolean = false,
    /** The newest group seen this run of the app, kept after it ends, so a guest can be told it has ended
     *  (.ai/plans/scan-and-run.md). */
    val lastGroup: SessionMembership? = null,
)

/** Groups for the signed-in account, owned by [nz.skelstar.dotwatcher.AppViewModel], like crew and events. */
class GroupsModel(
    private val repository: DotWatcherRepository,
    private val scope: CoroutineScope,
) {
    private val _state = MutableStateFlow(GroupsUiState())
    val state: StateFlow<GroupsUiState> = _state

    fun refresh() {
        scope.launch { refreshNow() }
    }

    /** Reloads the list. A network failure keeps what is already shown. */
    suspend fun refreshNow() {
        val response = runCatching { repository.getMySessions() }.getOrNull()
        if (response?.isSuccessful == true) {
            val joined = response.body().orEmpty()
            _state.update { it.copy(joined = joined, loaded = true, lastGroup = joined.firstOrNull() ?: it.lastGroup) }
        }
    }

    /** Leaves a group. Tracking (if any) carries on: the group just stops seeing the person by name. */
    fun leave(sessionId: String) {
        scope.launch {
            val response = runCatching { repository.leaveSession(sessionId) }.getOrNull()
            if (response?.isSuccessful == true) {
                _state.update { state -> state.copy(joined = state.joined.filterNot { it.sessionId == sessionId }, error = null) }
            } else {
                _state.update { it.copy(error = "Couldn't leave the group. Check your connection and try again.") }
            }
        }
    }

    fun clearError() {
        _state.update { it.copy(error = null) }
    }

    fun clear() {
        _state.value = GroupsUiState()
    }
}
