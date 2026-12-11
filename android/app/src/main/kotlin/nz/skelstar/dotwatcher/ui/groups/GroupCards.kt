package nz.skelstar.dotwatcher.ui.groups

import nz.skelstar.dotwatcher.ui.landing.signClickable
import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.Spacer
import androidx.compose.material.icons.filled.Group
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import nz.skelstar.dotwatcher.ui.landing.FittedSignLine
import nz.skelstar.dotwatcher.ui.start.TileSpan
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Surface
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.groups.groupTime
import java.time.Instant
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.groups.GroupTime
import nz.skelstar.dotwatcher.groups.GroupOrganiserActions
import nz.skelstar.dotwatcher.groups.AlertOnJoinActions
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.Switch
import nz.skelstar.dotwatcher.ui.nearby.EntryCodeSection
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.ui.Alignment
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.runtime.collectAsState
import nz.skelstar.dotwatcher.groups.GroupAreaActions
import nz.skelstar.dotwatcher.ui.map.JoinRange
import nz.skelstar.dotwatcher.ui.map.JoinRangePreview
import nz.skelstar.dotwatcher.ui.nearby.RadiusChips
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.network.SessionMembership
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material3.Icon
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextOverflow
import nz.skelstar.dotwatcher.groups.groupSignHeader
import nz.skelstar.dotwatcher.groups.groupSignLine
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

// Groups (see .ai/plans/go-and-groups.md, mock-up .ai/mockups/go-and-groups-before-go.html, option B): a group
// joined from the start screen waits for Go. This card says so, and is where the person leaves it.

/**
 * The group sign above Go (option D in the "Group button on the start screen" mock-up): every group the person is
 * in, one row each with a gear, in the palette's accent colours. A row opens that group's [GroupSheet], which holds
 * what the big group cards used to: the organiser's controls, or Leave. Matches iOS's `GroupSign`.
 */
@Composable
fun GroupSign(
    groups: List<SessionMembership>,
    onOpen: (SessionMembership) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = animatedSignColors()
    val ink = colors.accentInk
    val text = TextStyle(fontFamily = SignFontFamily, color = ink)
    Column(
        modifier = modifier
            .fillMaxWidth()
            .background(colors.accent)
            .signEdge(colors.edgeFor(SignEdgeKind.Accent))
            .padding(bottom = 6.dp),
    ) {
        Text(
            text = groupSignHeader(groups.size),
            style = text.copy(fontSize = 11.sp, letterSpacing = 1.sp),
            modifier = Modifier
                .padding(start = 16.dp, top = 10.dp, end = 16.dp, bottom = 2.dp)
                .semantics { heading() },
        )
        groups.forEachIndexed { index, group ->
            if (index > 0) {
                Box(
                    Modifier
                        .padding(horizontal = 16.dp)
                        .fillMaxWidth()
                        .height(2.dp)
                        .background(ink.copy(alpha = 0.25f)),
                )
            }
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .signClickable(ink, onClickLabel = "Open the group's settings") { onOpen(group) }
                    .padding(start = 16.dp, top = 6.dp, end = 14.dp, bottom = 6.dp),
            ) {
                Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(
                        text = group.sessionName,
                        style = text.copy(fontSize = 20.sp),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                    Text(
                        text = groupSignLine(group, null),
                        style = text.copy(fontSize = 12.sp),
                    )
                }
                // About the size of the Join and Create icons; no frame, since the whole row is the button.
                Icon(Icons.Filled.Settings, contentDescription = null, tint = ink, modifier = Modifier.size(36.dp))
            }
        }
    }
}

/**
 * The group sign at 6x1, 4x2 and 2x2 ([span]; .ai/mockups/tile-library.html, Group sign): the one group's name, or how
 * many there are. One group opens its sheet, several open the list. With no groups it's edit mode's sample. Matches
 * iOS's `GroupTile`.
 */
@Composable
fun GroupTile(
    groups: List<SessionMembership>,
    span: TileSpan,
    onOpen: (SessionMembership) -> Unit,
    onOpenList: () -> Unit,
) {
    val colors = animatedSignColors()
    val ink = colors.accentInk
    val only = groups.singleOrNull()
    val title = only?.sessionName ?: if (groups.isEmpty()) "Your groups" else "${groups.size} groups"
    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(colors.accent)
            .signEdge(colors.edgeFor(SignEdgeKind.Accent))
            .signClickable(
                colors.accentInk,
                onClickLabel = if (only != null) "Open the group's settings" else "Open the list of your groups",
            ) { if (only != null) onOpen(only) else onOpenList() }
            .semantics { contentDescription = if (only != null) "Group. $title" else "You're in $title" },
    ) {
        val content = Modifier.fillMaxSize().clearAndSetSemantics { }
        when {
            span.h == 1 -> Row(
                modifier = content.padding(horizontal = 14.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Icon(Icons.Filled.Group, contentDescription = null, tint = ink, modifier = Modifier.size(26.dp))
                FittedSignLine(title, ink, size = 18, minimum = 12, Modifier.weight(1f))
                Icon(
                    if (only != null) Icons.Filled.Settings else Icons.AutoMirrored.Filled.KeyboardArrowRight,
                    contentDescription = null, tint = ink, modifier = Modifier.size(24.dp),
                )
            }
            span.w < 4 -> Column(content.padding(10.dp)) {
                Icon(
                    Icons.Filled.Group, contentDescription = null, tint = ink,
                    modifier = Modifier.align(Alignment.End).size(30.dp),
                )
                Spacer(Modifier.weight(1f))
                Text(
                    text = title,
                    style = TextStyle(fontFamily = SignFontFamily, color = ink, fontSize = 15.sp, lineHeight = 19.sp),
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis,
                )
            }
            else -> Row(
                modifier = content.padding(horizontal = 16.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    FittedSignLine(if (only != null) "GROUP" else "YOUR GROUPS", ink, size = 11, minimum = 7)
                    FittedSignLine(title, ink, size = 20, minimum = 14)
                }
                Icon(
                    if (only != null) Icons.Filled.Settings else Icons.Filled.Group,
                    contentDescription = null, tint = ink, modifier = Modifier.size(36.dp),
                )
            }
        }
    }
}

/** One group, opened from its row on the group sign: the organiser's controls on their own group (with
 *  [organiser]), Leave on anyone else's. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun GroupSheet(
    group: SessionMembership,
    isOut: Boolean,
    time: GroupTime?,
    onLeave: () -> Unit,
    onDismiss: () -> Unit,
    error: String? = null,
    organiser: GroupOrganiserActions? = null,
) {
    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    ) {
        Column(
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .navigationBarsPadding()
                .padding(horizontal = 24.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            GroupInCard(group = group, isOut = isOut, time = time, onLeave = onLeave, organiser = organiser)
            error?.let { Text(text = it, color = MaterialTheme.colorScheme.error) }
            Button(onClick = onDismiss, modifier = Modifier.fillMaxWidth().padding(top = 8.dp)) { Text("Done") }
        }
    }
}

/**
 * One group the person is in, on the start screen. [isOut] is whether they are tracking right now: out,
 * the group can see them; not out, nobody can yet. With [organiser] (their own group) the card carries the
 * organiser's controls, since a group has no session map: Ping here, Choose on map (a join location somewhere
 * else), the entry code, and End group in place of Leave.
 */
@Composable
fun GroupInCard(
    group: SessionMembership,
    isOut: Boolean,
    onLeave: () -> Unit,
    modifier: Modifier = Modifier,
    /** When the group ends; null (an older server) shows no time. */
    time: GroupTime? = null,
    organiser: GroupOrganiserActions? = null,
) {
    var confirmLeave by remember { mutableStateOf(false) }
    var confirmEnd by remember { mutableStateOf(false) }
    var showCode by remember { mutableStateOf(false) }
    var showPicker by remember { mutableStateOf(false) }
    /** A nearby group's entry code, loaded for the dashed code box; null while loading or when there's none. */
    var entryCode by remember(group.sessionId) { mutableStateOf<String?>(null) }
    var message by remember { mutableStateOf<String?>(null) }
    var busy by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    val entryCodeActions = organiser?.entryCode
    LaunchedEffect(group.sessionId, entryCodeActions != null) {
        entryCodeActions?.load()?.onSuccess { entryCode = it }
    }
    // The code joiners need (mock-up .ai/mockups/go-and-groups-join.html): a nearby group's entry code when
    // one is set, otherwise a private group's invite code.
    val shownCode: Pair<String, String>? = when {
        group.nearby == true -> entryCode?.let { "Entry code" to it }
        group.inviteCode.isNotEmpty() -> "Invite code" to group.inviteCode
        else -> null
    }
    OutlinedCard(
        modifier = modifier.fillMaxWidth(),
        border = BorderStroke(2.dp, MaterialTheme.colorScheme.outline),
    ) {
        Column(
            modifier = Modifier.padding(start = 16.dp, top = 12.dp, end = 16.dp, bottom = 4.dp),
            verticalArrangement = Arrangement.spacedBy(4.dp),
        ) {
            val label = if (organiser != null) "YOUR GROUP" else "YOU'RE IN"
            Text(
                text = time?.let { "$label · ENDS ${it.endsAt} · ${it.left.uppercase()}" } ?: label,
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Text(text = group.sessionName, style = MaterialTheme.typography.titleLarge)
            Text(
                text = when {
                    organiser != null && group.nearby == true ->
                        "People near your join location see it on their start screen. You don't need to be out."
                    organiser != null -> "Only people with the invite code can join."
                    isOut -> "You're out, so everyone in the group can see you by name."
                    else -> "Not out yet. Nobody in the group can see you until you press Go."
                },
                style = MaterialTheme.typography.bodyMedium,
            )
            if (organiser == null) {
                // An outlined button in the error colour, so it reads as a button (as on iOS).
                OutlinedButton(
                    onClick = { confirmLeave = true },
                    border = BorderStroke(1.dp, MaterialTheme.colorScheme.error),
                    colors = ButtonDefaults.outlinedButtonColors(contentColor = MaterialTheme.colorScheme.error),
                    modifier = Modifier.padding(top = 6.dp),
                ) {
                    Text("Leave group")
                }
            } else {
                shownCode?.let { (label, code) ->
                    CodeBox(
                        label = label,
                        code = code,
                        // Invite codes are fixed; only a nearby group's entry code can change.
                        changeLabel = if (entryCodeActions != null) (if (showCode) "Done" else "Change") else null,
                        onChange = { showCode = !showCode },
                    )
                }
                // Two rows: where people join (Ping here, or a point chosen on the map), then the code and End.
                if (organiser.ping != null || organiser.setJoinLocationAt != null) {
                    Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                        organiser.ping?.let { ping ->
                            TextButton(
                                onClick = {
                                    scope.launch {
                                        busy = true
                                        message = ping()
                                        busy = false
                                    }
                                },
                                enabled = !busy,
                            ) { Text("Ping here") }
                        }
                        if (organiser.setJoinLocationAt != null) {
                            TextButton(onClick = { showPicker = true }, enabled = !busy) { Text("Choose on map") }
                        }
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    // With a code set, the box above carries Change; this is only for adding one.
                    if (entryCodeActions != null && entryCode == null) {
                        TextButton(onClick = { showCode = !showCode }) {
                            Text(if (showCode) "Hide code" else "Entry code")
                        }
                    }
                    TextButton(onClick = { confirmEnd = true }, enabled = !busy) {
                        Text("End group", color = MaterialTheme.colorScheme.error)
                    }
                }
                organiser.alertOnJoin?.let { AlertOnJoinRow(group.sessionId, it) }
                if (showCode) entryCodeActions?.let { EntryCodeSection(it, onChanged = { code -> entryCode = code }) }
                if (showPicker) {
                    JoinLocationPickerDialog(
                        group = group,
                        organiser = organiser,
                        onDismiss = { showPicker = false },
                        onSet = { message = it },
                    )
                }
                message?.let { Text(text = it, style = MaterialTheme.typography.bodyMedium) }
                organiser.area?.let { GroupAreaSection(group.sessionId, it) }
            }
        }
    }

    if (confirmLeave) {
        AlertDialog(
            onDismissRequest = { confirmLeave = false },
            title = { Text("Leave ${group.sessionName}?") },
            text = { Text("The group stops seeing you by name. Your crew still can.") },
            confirmButton = {
                TextButton(onClick = {
                    confirmLeave = false
                    onLeave()
                }) { Text("Leave") }
            },
            dismissButton = {
                TextButton(onClick = { confirmLeave = false }) { Text("Stay in") }
            },
        )
    }

    if (confirmEnd && organiser != null) {
        AlertDialog(
            onDismissRequest = { confirmEnd = false },
            title = { Text("End ${group.sessionName}?") },
            text = { Text("It ends for everyone and nobody new can join. Anyone out carries on with their own run.") },
            confirmButton = {
                TextButton(onClick = {
                    confirmEnd = false
                    scope.launch {
                        busy = true
                        message = organiser.end()
                        busy = false
                    }
                }) { Text("End group", color = MaterialTheme.colorScheme.error) }
            },
            dismissButton = { TextButton(onClick = { confirmEnd = false }) { Text("Keep it") } },
        )
    }
}

/** A join code inside a dashed box, with Change on the right when [changeLabel] is set. */
@Composable
private fun CodeBox(label: String, code: String, changeLabel: String?, onChange: () -> Unit) {
    val ink = MaterialTheme.colorScheme.onSurface
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier
            .padding(top = 6.dp)
            .fillMaxWidth()
            .drawBehind {
                drawRoundRect(
                    color = ink,
                    cornerRadius = CornerRadius(8.dp.toPx()),
                    style = Stroke(
                        width = 1.5.dp.toPx(),
                        pathEffect = PathEffect.dashPathEffect(floatArrayOf(4.dp.toPx(), 3.dp.toPx())),
                    ),
                )
            }
            .padding(start = 10.dp, end = 2.dp, top = 2.dp, bottom = 2.dp)
            .heightIn(min = 40.dp),
    ) {
        Text(text = label, style = MaterialTheme.typography.bodyMedium)
        SelectionContainer(modifier = Modifier.weight(1f)) {
            Text(
                text = code,
                fontFamily = FontFamily.Monospace,
                fontWeight = FontWeight.Bold,
                fontSize = 18.sp,
                letterSpacing = 2.sp,
            )
        }
        changeLabel?.let { TextButton(onClick = onChange) { Text(it) } }
    }
}

/**
 * On the organiser's card for a nearby group: how big the join area is, and chips to change it. The join location
 * stays put; only the size changes. A map of the area shows when this phone knows where the join location is (it
 * set it, by creating the group or Ping here, since the app opened). Matches iOS's `GroupAreaSection`.
 */
@Composable
private fun GroupAreaSection(sessionId: String, area: GroupAreaActions) {
    val scope = rememberCoroutineScope()
    // organiserActions builds new flows on every call, so hold on to the first ones for this group.
    val flows = remember(sessionId) { area }
    val current by flows.radiusMeters.collectAsState(initial = null)
    val joinLocation by flows.joinLocation.collectAsState(initial = null)
    var chosen by remember(sessionId) { mutableStateOf<Int?>(null) }
    var message by remember(sessionId) { mutableStateOf<String?>(null) }
    var busy by remember(sessionId) { mutableStateOf(false) }
    val shown = chosen ?: current ?: return

    Column(
        modifier = Modifier.padding(top = 6.dp, bottom = 8.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Text(text = "Join area", style = MaterialTheme.typography.labelLarge)
        RadiusChips(
            selected = shown,
            onSelect = { radius ->
                if (busy || radius == shown) return@RadiusChips
                chosen = radius
                scope.launch {
                    busy = true
                    message = flows.change(radius)
                    // The server's answer wins; on a failure the chips go back to it.
                    chosen = null
                    busy = false
                }
            },
        )
        joinLocation?.let { JoinRangePreview(JoinRange(it.latitude, it.longitude, shown)) }
        message?.let { Text(text = it, style = MaterialTheme.typography.bodyMedium) }
    }
}

/**
 * Top-left on the Go map, under the wordmark: "‹ Home" to reach the start screen while tracking carries on (to
 * join a group while out), and, when the person is in any groups, a chip naming the newest with its time left.
 * Tapping the chip opens [GroupsOnMapSheet].
 */
@Composable
fun GoMapGroupBar(
    groups: List<SessionMembership>,
    now: Instant,
    onHome: () -> Unit,
    onOpenGroups: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier = modifier, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        MapPill(onClick = onHome, contentDescription = "Back to the start screen") {
            Text(text = "‹ Home", fontSize = 13.sp, fontWeight = FontWeight.SemiBold, color = Color(0xFF1B2321))
        }
        groups.firstOrNull()?.let { newest ->
            val time = groupTime(newest.endsAt, now)
            MapPill(onClick = onOpenGroups, contentDescription = "Your groups") {
                Column {
                    Text(
                        text = buildString {
                            append(if (groups.size > 1) "${groups.size} GROUPS" else "GROUP")
                            time?.let { append(" · ${it.left.uppercase()}") }
                        },
                        fontSize = 9.sp,
                        letterSpacing = 0.8.sp,
                        color = Color(0xFF5A6662),
                    )
                    Text(text = newest.sessionName, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = Color(0xFF1B2321))
                }
            }
        }
    }
}

@Composable
private fun MapPill(onClick: () -> Unit, contentDescription: String, content: @Composable () -> Unit) {
    Surface(
        shape = RoundedCornerShape(14.dp),
        color = Color.White.copy(alpha = 0.94f),
        shadowElevation = 3.dp,
        modifier = Modifier.clickable(role = Role.Button, onClickLabel = contentDescription, onClick = onClick),
    ) {
        Row(modifier = Modifier.padding(horizontal = 12.dp, vertical = 7.dp)) { content() }
    }
}

/** The groups the person is in, from the Go map and the start screen's group tile: each with its end time, and Leave or,
 *  for one they organise, the organiser's controls. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun GroupsOnMapSheet(
    groups: List<SessionMembership>,
    now: Instant,
    onLeave: (sessionId: String) -> Unit,
    onDismiss: () -> Unit,
    error: String? = null,
    isOut: Boolean = true,
    /** The organiser's controls for groups the person organised; null shows Leave on every card. */
    organiserActions: ((SessionMembership) -> GroupOrganiserActions)? = null,
) {
    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    ) {
        Column(
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .navigationBarsPadding()
                .padding(horizontal = 24.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Text(text = "Your groups", style = MaterialTheme.typography.headlineSmall)
            Text(
                text = "Everyone in these groups sees you by name while you're out.",
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            if (groups.isEmpty()) {
                Text("You're not in any groups now.")
            }
            groups.forEach { group ->
                GroupInCard(
                    group = group,
                    isOut = isOut,
                    time = groupTime(group.endsAt, now),
                    onLeave = { onLeave(group.sessionId) },
                    organiser = organiserActions?.takeIf { group.isOwner }?.invoke(group),
                )
            }
            error?.let { Text(text = it, color = MaterialTheme.colorScheme.error) }
            Button(onClick = onDismiss, modifier = Modifier.fillMaxWidth().padding(top = 8.dp)) { Text("Done") }
        }
    }
}

/** The organiser's "Get a notification when someone joins (in app)" for their group: a switch that reads and sets the server's
 *  setting. Hidden until it has loaded, and on a server without it. Same as iOS's `AlertOnJoinToggle`. */
@Composable
private fun AlertOnJoinRow(sessionId: String, actions: AlertOnJoinActions) {
    var enabled by remember(sessionId) { mutableStateOf<Boolean?>(null) }
    var busy by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    LaunchedEffect(sessionId) { enabled = actions.load() }
    val on = enabled ?: return
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .toggleable(
                value = on,
                enabled = !busy,
                role = Role.Switch,
                onValueChange = { wanted ->
                    enabled = wanted
                    busy = true
                    scope.launch {
                        enabled = actions.change(wanted) ?: !wanted
                        busy = false
                    }
                },
            ),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text("Get a notification when someone joins (in app)", style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
        // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
        Switch(checked = on, onCheckedChange = null, enabled = !busy)
    }
}
