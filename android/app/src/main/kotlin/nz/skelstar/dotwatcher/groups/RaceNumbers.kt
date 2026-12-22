package nz.skelstar.dotwatcher.groups

import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.network.SessionMembership

// Scan and Run (.ai/plans/scan-and-run.md, "Initials or number"): a group shows people by their initials, as before,
// or by the number they were given (a bib, a sail number). The organiser picks when making the group, and it can't
// change. In a number group everyone types their number to join, plus an optional name. Matches iOS's
// RaceNumbers.swift, word for word.

enum class GroupShownBy(val serverValue: String) {
    Initials("initials"),
    Number("number");

    val label: String
        get() = when (this) {
            Initials -> "Initials"
            Number -> "Number"
        }

    /** The line under the New group sheet's choice. */
    val note: String
        get() = when (this) {
            Initials -> "Everyone is shown by their initials, as in any group."
            Number -> "People who join type the number they were given, like a bib. You're shown by your initials, and crew still see initials. " +
                "This can't be changed once the group is made."
        }

    companion object {
        /** As the server sends it. Anything this build doesn't know reads as initials. */
        fun fromServer(value: String?): GroupShownBy =
            entries.firstOrNull { it.serverValue == value?.lowercase() } ?: Initials
    }
}

val NearbyEvent.shownByChoice: GroupShownBy get() = GroupShownBy.fromServer(shownBy)
val SessionMembership.shownByChoice: GroupShownBy get() = GroupShownBy.fromServer(shownBy)

/** A race number as the server takes it: 1 to 6 letters or digits, spaces dropped, letters made capitals. */
const val RACE_NUMBER_MAX_LENGTH = 6
const val RACE_NAME_MAX_LENGTH = 40

/** What the number field keeps of what was typed. */
fun cleanRaceNumber(typed: String): String =
    typed.uppercase().filter { it in 'A'..'Z' || it in '0'..'9' }.take(RACE_NUMBER_MAX_LENGTH)

fun isValidRaceNumber(value: String): Boolean = value.isNotEmpty() && cleanRaceNumber(value) == value

/** What a joiner typed for a group shown by number. */
data class RaceEntry(val number: String, val name: String = "") {
    /** The name to send, or null when left blank. */
    val nameToSend: String? get() = name.trim().takeIf { it.isNotEmpty() }
}
