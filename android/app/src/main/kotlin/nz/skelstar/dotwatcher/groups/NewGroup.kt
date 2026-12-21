package nz.skelstar.dotwatcher.groups

import nz.skelstar.dotwatcher.nearby.NearbyDraft
import nz.skelstar.dotwatcher.network.SessionMembership

// The New group sheet (plan: .ai/plans/create-group-sheet.md, mock-up: .ai/mockups/create-group-sheet.html).

/** Group length choices, in hours, with their labels. The server accepts 1-240; these are the presets offered. */
val GROUP_LENGTH_OPTIONS: List<Pair<Int, String>> = listOf(
    3 to "3 hours", 6 to "6 hours", 12 to "12 hours", 24 to "24 hours",
    48 to "2 days", 72 to "3 days", 120 to "5 days", 240 to "10 days",
)

/** Default group length, in hours. */
const val DEFAULT_GROUP_LENGTH_HOURS = 12

/** What the tile preview shows before a name is typed (faded), and the name field's placeholder. */
const val NEW_GROUP_SAMPLE_NAME = "Saturday long run"

/** Everything the New group sheet asks for. [nearby] is null when the group isn't shown to people nearby. */
data class NewGroupDraft(
    val name: String,
    val lengthHours: Int,
    val nearby: NearbyDraft?,
    val alertOnJoin: Boolean,
    val rule: GroupRule,
    /** "People are shown by" (.ai/plans/scan-and-run.md). Fixed once the group is made. */
    val shownBy: GroupShownBy = GroupShownBy.Initials,
    /** "Let people without an account join": the invite code works for a guest too. */
    val allowGuests: Boolean = false,
)

/** What pressing Create group came to. */
sealed interface CreateGroupOutcome {
    data class Created(val group: SessionMembership) : CreateGroupOutcome

    /** The organiser already has a group running (the server's 409): its id, so it can be ended first. */
    data class AlreadyHasGroup(val sessionId: String) : CreateGroupOutcome

    data class Failed(val message: String) : CreateGroupOutcome
}
