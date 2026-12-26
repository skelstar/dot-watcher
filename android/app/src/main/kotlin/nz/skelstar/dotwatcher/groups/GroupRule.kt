package nz.skelstar.dotwatcher.groups

import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.network.SessionMembership

// Who sees who: a group's rule (plan: .ai/plans/group-rules.md, mock-up: .ai/mockups/group-rules.html). The organiser
// picks it when making the group and can only make it stricter later. The server enforces it (CasualVisibility);
// everything here only explains it. Matches iOS's GroupRules.swift, word for word.

enum class GroupRule(val serverValue: String) {
    /** Members see each other by name. The default, and every group from an older server. */
    Everyone("everyone"),

    /** "No names": members see each other as dots without a name, at any distance. Crew and the organiser by name. */
    Anon("anon"),

    /** "Organiser only": only the organiser sees members; members see nobody in the group, not even their crew. */
    Organiser("organiser");

    /** The one word under its picture. */
    val label: String
        get() = when (this) {
            Everyone -> "Everyone"
            Anon -> "No names"
            Organiser -> "Organiser only"
        }

    /** How far it hides; a group's rule can only move up. */
    val strictness: Int get() = ordinal

    /** Under the pictures on the New group sheet, said to the organiser. */
    val note: String
        get() = when (this) {
            Everyone -> "Members see each other by name."
            Anon -> "Members see where everyone is, but not who. Their crew and you still show by name."
            Organiser -> "Members see nobody, not even their crew or you. Only you see everyone. For a rogaine."
        }

    /** The New group sheet's "who sees you" line, said to the organiser. */
    val organiserSeesLine: String
        get() = when (this) {
            Everyone, Anon -> "Everyone in the group sees your name and location while you're tracking on Go."
            Organiser -> "Nobody in the group sees you. You see everyone in it until it ends."
        }

    /** Follows "Ends <time>." on the New group sheet. */
    val afterEnd: String
        get() = when (this) {
            Everyone -> "After that, members who aren't your crew no longer see who you are."
            Anon -> "After that, members who aren't crew see each other as anyone else would: a grey dot nearby, or nothing."
            Organiser -> "After that, you stop seeing them, and they see their crew again."
        }

    /** The join sheet's line: what joining means for the person joining. [organiser] is the organiser's name. */
    fun joinLine(organiser: String?, until: String?): String {
        val who = organiser ?: "The organiser"
        return when (this) {
            Everyone -> "Everyone in this group sees you by name on their map, wherever they are, while you're tracking."
            Anon -> "Everyone in this group sees your dot, but not who you are. $who and your crew see who you are."
            Organiser -> {
                val end = until?.let { ", until $it" } ?: ", until it ends"
                "Nobody else in this group can see you, not even your crew. Only $who can$end."
            }
        }
    }

    /** For a member, in their group card and "Who can see me": who sees them while they're out. [until] is a
     *  phrase such as "until it ends". */
    fun memberLine(organiser: String?, until: String): String = when (this) {
        Everyone -> "Everyone in it sees you by name $until."
        Anon -> "Everyone in it sees your dot but not your name $until. ${organiser ?: "The organiser"} and your crew see who you are."
        Organiser -> "Only ${organiser ?: "the organiser"} sees you $until. Nobody else does: not the group, your crew or anyone nearby."
    }

    /** For the organiser, on their own group card. */
    val organiserCardLine: String
        get() = when (this) {
            Everyone -> "Members see each other by name."
            Anon -> "Members see each other's dots, but not their names. You see everyone by name."
            Organiser -> "Only you see members. They see nobody in the group, not even their crew."
        }

    companion object {
        /** The rule as the server sent it. Missing (an older server) is Everyone; anything unknown, which a newer
         *  server could send, is read as the strictest, so the app never promises more than the server shows. */
        fun fromServer(value: String?): GroupRule =
            if (value == null) Everyone else entries.firstOrNull { it.serverValue == value } ?: Organiser

        /** The strictest rule among some groups (for a line covering all of them). */
        fun strictest(groups: List<SessionMembership>): GroupRule =
            groups.maxOfOrNull { it.rule } ?: Everyone
    }
}

val SessionMembership.rule: GroupRule get() = GroupRule.fromServer(visibility)

val NearbyEvent.rule: GroupRule get() = GroupRule.fromServer(visibility)
