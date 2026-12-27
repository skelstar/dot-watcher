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
import nz.skelstar.dotwatcher.groups.groupEndWords
import nz.skelstar.dotwatcher.groups.groupSignHeader
import nz.skelstar.dotwatcher.groups.groupSignLine
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors
import android.content.Context
import android.content.Intent
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.VerticalDivider
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.withStyle
import kotlinx.coroutines.flow.emptyFlow
import nz.skelstar.dotwatcher.BuildConfig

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
            text = groupSignHeader(groups.size, joined = groups.singleOrNull()?.isOwner == false),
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
                        text = groupSignLine(group, groupEndWords(group.endsAt, java.time.Instant.now())),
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
    if (organiser != null) {
        OrganiserGroupSheet(group = group, time = time, organiser = organiser, onDismiss = onDismiss, error = error)
        return
    }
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
 * The organiser's own group, opened from the group tile (mock-up .ai/mockups/group-sheet-tidy.html, as iOS's
 * `OrganiserGroupForm`): the name and when it ends, then a section for who can join and one for notifications, and
 * End group on its own at the bottom. Holds what [GroupInCard]'s organiser controls do, grouped; "Your groups" on the
 * Go map still uses the card. Android has no group rules yet, so there's no "Who sees who" section.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun OrganiserGroupSheet(
    group: SessionMembership,
    time: GroupTime?,
    organiser: GroupOrganiserActions,
    onDismiss: () -> Unit,
    error: String?,
) {
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    var confirmEnd by remember { mutableStateOf(false) }
    var showPicker by remember { mutableStateOf(false) }
    var showCode by remember { mutableStateOf(false) }
    var message by remember { mutableStateOf<String?>(null) }
    var busy by remember { mutableStateOf(false) }
    val entryCodeActions = organiser.entryCode
    var entryCode by remember(group.sessionId) { mutableStateOf<String?>(null) }
    var codeLoaded by remember(group.sessionId) { mutableStateOf(false) }
    LaunchedEffect(group.sessionId, entryCodeActions != null) {
        entryCodeActions?.load()?.onSuccess { entryCode = it }
        codeLoaded = true
    }
    // organiserActions builds new flows on every call, so hold on to the first ones for this group.
    val area = remember(group.sessionId) { organiser.area }
    val radiusFlow = remember(group.sessionId) { area?.radiusMeters ?: emptyFlow() }
    val locationFlow = remember(group.sessionId) { area?.joinLocation ?: emptyFlow() }
    val radius by radiusFlow.collectAsState(initial = null)
    val joinLocation by locationFlow.collectAsState(initial = null)
    val isNearby = group.nearby == true

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    ) {
        Column(
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .navigationBarsPadding()
                .padding(horizontal = 16.dp)
                .padding(bottom = 24.dp),
        ) {
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.End) {
                TextButton(onClick = onDismiss) { Text("Done", fontWeight = FontWeight.SemiBold) }
            }
            // The name, and one line for when it ends.
            Column(modifier = Modifier.padding(horizontal = 4.dp)) {
                Text(
                    text = group.sessionName,
                    style = MaterialTheme.typography.headlineSmall,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier.semantics { heading() },
                )
                time?.let {
                    Text(
                        text = buildAnnotatedString {
                            withStyle(SpanStyle(fontWeight = FontWeight.SemiBold)) { append("Ends ${it.endsAt}") }
                            append(" · ${it.left}")
                        },
                        style = MaterialTheme.typography.bodyMedium,
                    )
                }
            }

            SectionTitle("Who can join")
            SectionCard {
                if (isNearby) {
                    val shownRadius = radius
                    joinLocation?.let { fix ->
                        if (shownRadius != null) JoinRangePreview(JoinRange(fix.latitude, fix.longitude, shownRadius))
                    }
                    if (organiser.ping != null || organiser.setJoinLocationAt != null) {
                        Row(modifier = Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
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
                                    modifier = Modifier.weight(1f),
                                ) { Text("Use my location") }
                            }
                            if (organiser.ping != null && organiser.setJoinLocationAt != null) VerticalDivider()
                            if (organiser.setJoinLocationAt != null) {
                                TextButton(
                                    onClick = { showPicker = true },
                                    enabled = !busy,
                                    modifier = Modifier.weight(1f),
                                ) { Text("Choose on map") }
                            }
                        }
                    }
                    area?.let {
                        HorizontalDivider()
                        Box(modifier = Modifier.padding(horizontal = 16.dp)) {
                            GroupAreaSection(group.sessionId, it, showsMap = false)
                        }
                    }
                    entryCodeActions?.let { actions ->
                        HorizontalDivider()
                        SheetRow(label = "Entry code", onClick = { showCode = !showCode }) {
                            when {
                                !codeLoaded -> Text("…", color = MaterialTheme.colorScheme.onSurfaceVariant)
                                entryCode != null -> CodeText(entryCode!!)
                                else -> Text("Off", color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                            Icon(
                                imageVector = Icons.AutoMirrored.Filled.KeyboardArrowRight,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.rotate(if (showCode) 90f else 0f),
                            )
                        }
                        if (showCode) {
                            Box(modifier = Modifier.padding(start = 16.dp, end = 16.dp, bottom = 12.dp)) {
                                EntryCodeSection(actions, onChanged = { code -> entryCode = code })
                            }
                        }
                    }
                }
                if (group.inviteCode.isNotEmpty()) {
                    if (isNearby) HorizontalDivider()
                    SheetRow(label = "Invite code") {
                        SelectionContainer { CodeText(group.inviteCode) }
                        Button(
                            onClick = { context.shareGroupInvite(group.inviteCode, group.watchCode) },
                            contentPadding = ButtonDefaults.TextButtonContentPadding,
                        ) { Text("Share") }
                    }
                }
            }
            Text(
                text = if (isNearby) {
                    "People in the yellow area see ${group.sessionName} on their start screen" +
                        (if (entryCode != null) " and need the entry code" else "") +
                        ". Anyone with the invite code can join from anywhere."
                } else {
                    "Only people with the invite code can join."
                },
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(start = 4.dp, end = 4.dp, top = 6.dp),
            )
            message?.let {
                Text(
                    text = it,
                    style = MaterialTheme.typography.bodyMedium,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.padding(start = 4.dp, top = 6.dp),
                )
            }

            organiser.allowGuests?.let { actions ->
                SectionTitle("Without an account")
                SectionCard {
                    Box(modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp)) {
                        OrganiserSwitchRow(
                            group.sessionId, label = "Let people without an account join",
                            load = actions.load, change = actions.change,
                        )
                    }
                }
            }

            organiser.alertOnJoin?.let { actions ->
                SectionTitle("Notifications")
                SectionCard {
                    Box(modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp)) {
                        AlertOnJoinRow(group.sessionId, actions, label = "When someone joins")
                    }
                }
            }

            // On its own at the bottom, so it isn't hit by mistake.
            SectionCard(modifier = Modifier.padding(top = 28.dp)) {
                TextButton(
                    onClick = { confirmEnd = true },
                    enabled = !busy,
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text("End group", color = MaterialTheme.colorScheme.error, fontWeight = FontWeight.SemiBold)
                }
            }
            error?.let {
                Text(text = it, color = MaterialTheme.colorScheme.error, modifier = Modifier.padding(top = 8.dp))
            }
        }
    }

    if (showPicker) {
        JoinLocationPickerDialog(
            group = group,
            organiser = organiser,
            onDismiss = { showPicker = false },
            onSet = { message = it },
        )
    }
    if (confirmEnd) {
        AlertDialog(
            onDismissRequest = { confirmEnd = false },
            title = { Text("End ${group.sessionName}?") },
            text = { Text("It ends for everyone and nobody new can join. Anyone tracking carries on.") },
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

/** A section's small title above its card, as in the organiser's group sheet. */
@Composable
private fun SectionTitle(text: String) {
    Text(
        text = text.uppercase(),
        style = MaterialTheme.typography.labelMedium,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        modifier = Modifier.padding(start = 4.dp, top = 20.dp, bottom = 6.dp),
    )
}

/** A section's rows on one rounded card. */
@Composable
private fun SectionCard(modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    Surface(
        shape = RoundedCornerShape(12.dp),
        color = MaterialTheme.colorScheme.surfaceVariant,
        modifier = modifier.fillMaxWidth(),
    ) {
        Column(modifier = Modifier.clip(RoundedCornerShape(12.dp))) { content() }
    }
}

/** One row of a section: a label on the left, [value] on the right. With [onClick] the whole row is the button. */
@Composable
private fun SheetRow(label: String, onClick: (() -> Unit)? = null, value: @Composable () -> Unit) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier
            .fillMaxWidth()
            .then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier)
            .heightIn(min = 48.dp)
            .padding(horizontal = 16.dp, vertical = 6.dp),
    ) {
        Text(text = label, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
        value()
    }
}

/** A join code, spaced and bold, as in the code boxes. */
@Composable
private fun CodeText(code: String) {
    Text(text = code, fontFamily = FontFamily.Monospace, fontWeight = FontWeight.Bold, fontSize = 17.sp, letterSpacing = 2.sp)
}

/** Shares a group's invite: the same message as iOS's `InviteLink.shareMessage` and the session map's Share.
 *  [watchCode] is a race's separate watch code, which the watch link uses as its invite code can't watch. */
internal fun Context.shareGroupInvite(code: String, watchCode: String? = null) {
    val base = BuildConfig.WEB_BASE_URL.trimEnd('/')
    val message = "Join my DotWatcher session!\n\n" +
        "Tap to join in the app:\n$base/join/$code\n\n" +
        "Invite code: $code\n\n" +
        "Just want to watch?\n$base/code/${watchCode ?: code}"
    val send = Intent(Intent.ACTION_SEND).apply {
        type = "text/plain"
        putExtra(Intent.EXTRA_TEXT, message)
    }
    startActivity(Intent.createChooser(send, "Share invite"))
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
            // The small line above the name: when the group ends, and for the organiser that it's theirs.
            val label = if (organiser != null) "YOUR GROUP" else null
            val eyebrow = time?.let { listOfNotNull(label, "ENDS ${it.endsAt}", it.left.uppercase()).joinToString(" · ") }
                ?: label
            if (eyebrow != null) {
                Text(
                    text = eyebrow,
                    style = MaterialTheme.typography.labelMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            Text(text = group.sessionName, style = MaterialTheme.typography.titleLarge)
            Text(
                text = when {
                    organiser != null && group.nearby == true ->
                        "People near your join location see it on their start screen. You don't need to be tracking."
                    organiser != null -> "Only people with the invite code can join."
                    isOut -> "You're tracking, so everyone in the group can see you by name."
                    else -> "Not tracking yet. Nobody in the group can see you until you press Go."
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
                organiser.allowGuests?.let { actions ->
                    OrganiserSwitchRow(
                        group.sessionId, label = "Let people without an account join",
                        load = actions.load, change = actions.change,
                    )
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
            text = { Text("It ends for everyone and nobody new can join. Anyone tracking carries on.") },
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
private fun GroupAreaSection(
    sessionId: String,
    area: GroupAreaActions,
    /** False in the organiser's group sheet, which shows the map above its buttons. */
    showsMap: Boolean = true,
) {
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
        if (showsMap) joinLocation?.let { JoinRangePreview(JoinRange(it.latitude, it.longitude, shown)) }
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
                // Line heights set to iOS's: left alone, both lines take the theme's 24sp and the chip
                // comes out tall, with the two lines far apart.
                Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
                    Text(
                        text = buildString {
                            append(if (groups.size > 1) "${groups.size} GROUPS" else "GROUP")
                            time?.let { append(" · ${it.left.uppercase()}") }
                        },
                        fontSize = 9.sp,
                        lineHeight = 11.sp,
                        fontWeight = FontWeight.SemiBold,
                        letterSpacing = 0.8.sp,
                        color = Color(0xFF595959),
                    )
                    Text(
                        text = newest.sessionName,
                        fontSize = 15.sp,
                        lineHeight = 20.sp,
                        fontWeight = FontWeight.SemiBold,
                        letterSpacing = 0.sp,
                        color = Color(0xFF1B2321),
                    )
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
                text = "Everyone in these groups sees you by name while you're tracking.",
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
 *  setting. Greyed out until it has loaded, and on a server without it. Same as iOS's `AlertOnJoinToggle`. */
@Composable
private fun AlertOnJoinRow(
    sessionId: String,
    actions: AlertOnJoinActions,
    label: String = "Get a notification when someone joins (in app)",
) = OrganiserSwitchRow(sessionId, label, actions.load, actions.change)

/** A switch for one of the organiser's group settings: reads the server's setting and sets it. Greyed out until it has
 *  loaded, and on a server without it. */
@Composable
private fun OrganiserSwitchRow(
    sessionId: String,
    label: String,
    load: suspend () -> Boolean?,
    change: suspend (Boolean) -> Boolean?,
) {
    var enabled by remember(sessionId) { mutableStateOf<Boolean?>(null) }
    var busy by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    LaunchedEffect(sessionId) { enabled = load() }
    // Greyed out until it has loaded (and if it can't load), so the row never sits empty. As iOS.
    val on = enabled ?: false
    val usable = !busy && enabled != null
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .toggleable(
                value = on,
                enabled = usable,
                role = Role.Switch,
                onValueChange = { wanted ->
                    enabled = wanted
                    busy = true
                    scope.launch {
                        enabled = change(wanted) ?: !wanted
                        busy = false
                    }
                },
            ),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(label, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
        // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
        Switch(checked = on, onCheckedChange = null, enabled = usable)
    }
}
