package nz.skelstar.dotwatcher.ui.groups

import androidx.compose.animation.AnimatedContent
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Group
import androidx.compose.material.icons.filled.UnfoldMore
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SheetValue
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.groups.CreateGroupOutcome
import nz.skelstar.dotwatcher.groups.DEFAULT_GROUP_LENGTH_HOURS
import nz.skelstar.dotwatcher.groups.GROUP_LENGTH_OPTIONS
import nz.skelstar.dotwatcher.groups.GroupRule
import nz.skelstar.dotwatcher.groups.GroupShownBy
import nz.skelstar.dotwatcher.groups.NEW_GROUP_SAMPLE_NAME
import nz.skelstar.dotwatcher.groups.NewGroupDraft
import nz.skelstar.dotwatcher.location.Fix
import nz.skelstar.dotwatcher.nearby.NEARBY_MAX_TITLE_LENGTH
import nz.skelstar.dotwatcher.nearby.NearbyDraft
import nz.skelstar.dotwatcher.network.SessionMembership
import nz.skelstar.dotwatcher.ui.nearby.ActiveSessionDialog
import nz.skelstar.dotwatcher.ui.nearby.NearbyCreateSection
import nz.skelstar.dotwatcher.ui.start.TileSpan
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter

/**
 * The New group sheet (plan: .ai/plans/create-group-sheet.md, mock-up: .ai/mockups/create-group-sheet.html). A preview
 * of the group's start-screen tile, then the name, how long it lasts, nearby joining, who sees who
 * (.ai/plans/group-rules.md) and the join notification; the button at the bottom says what's missing. It stays open
 * while creating, so errors show here, and turns into "Group created" with the invite code to share. Matches iOS's
 * `CreateSessionView`.
 *
 * [onDismiss] gets the group when one was created, so the caller can carry on (back to the Go map if out).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NewGroupSheet(
    nearbyAvailable: Boolean,
    hasPreciseLocation: Boolean,
    onCreate: suspend (NewGroupDraft) -> CreateGroupOutcome,
    onEndThenCreate: suspend (sessionId: String, NewGroupDraft) -> CreateGroupOutcome,
    onDismiss: (created: SessionMembership?) -> Unit,
    /** Where the organiser is now, for the nearby range preview map. */
    loadPreviewFix: (suspend () -> Fix?)? = null,
) {
    var name by remember { mutableStateOf("") }
    var lengthHours by remember { mutableStateOf(DEFAULT_GROUP_LENGTH_HOURS) }
    var nearby by remember { mutableStateOf(NearbyDraft()) }
    var alertOnJoin by remember { mutableStateOf(false) }
    var allowGuests by remember { mutableStateOf(false) }
    var rule by remember { mutableStateOf(GroupRule.Everyone) }
    var shownBy by remember { mutableStateOf(GroupShownBy.Initials) }

    var created by remember { mutableStateOf<SessionMembership?>(null) }
    var isCreating by remember { mutableStateOf(false) }
    var errorText by remember { mutableStateOf<String?>(null) }
    var conflictSessionId by remember { mutableStateOf<String?>(null) }
    val creatingNow by rememberUpdatedState(isCreating)
    val scope = rememberCoroutineScope()

    val trimmedName = name.trim()
    val nearbyIsOn = nearbyAvailable && nearby.isOn
    // The line above Create group: what's stopping it, or null when it can be pressed.
    val missing = when {
        trimmedName.isEmpty() -> "Add a name"
        nearbyIsOn && !hasPreciseLocation -> "Allow precise location so people nearby can find you"
        nearbyIsOn && !nearby.isEntryCodeValid -> "Finish the entry code"
        else -> null
    }
    fun draft() = NewGroupDraft(
        name = trimmedName,
        lengthHours = lengthHours,
        nearby = nearby.copy(title = trimmedName).takeIf { nearbyIsOn },
        alertOnJoin = alertOnJoin,
        rule = rule,
        shownBy = shownBy,
        allowGuests = allowGuests,
    )
    fun create(action: suspend () -> CreateGroupOutcome) {
        scope.launch {
            isCreating = true
            errorText = null
            val outcome = action()
            isCreating = false
            when (outcome) {
                is CreateGroupOutcome.Created -> created = outcome.group
                is CreateGroupOutcome.AlreadyHasGroup -> conflictSessionId = outcome.sessionId
                is CreateGroupOutcome.Failed -> errorText = outcome.message
            }
        }
    }

    val sheetState = rememberModalBottomSheetState(
        skipPartiallyExpanded = true,
        // Not while creating: what comes of it shows here.
        confirmValueChange = { it != SheetValue.Hidden || !creatingNow },
    )
    ModalBottomSheet(onDismissRequest = { onDismiss(created) }, sheetState = sheetState) {
        AnimatedContent(targetState = created, label = "new group") { group ->
            if (group != null) {
                GroupCreated(group, onDone = { onDismiss(group) })
            } else {
                Column(modifier = Modifier.imePadding().navigationBarsPadding()) {
                    Header(trimmedName, onCancel = { if (!isCreating) onDismiss(null) })
                    Column(
                        verticalArrangement = Arrangement.spacedBy(24.dp),
                        modifier = Modifier
                            .weight(1f, fill = false)
                            .verticalScroll(rememberScrollState())
                            .padding(horizontal = 20.dp, vertical = 12.dp),
                    ) {
                        NameField(name, onNameChange = { if (it.length <= NEARBY_MAX_TITLE_LENGTH) name = it })
                        LengthField(lengthHours, rule, onLengthChange = { lengthHours = it })
                        if (nearbyAvailable) {
                            NearbyCreateSection(
                                draft = nearby,
                                onChange = { nearby = it },
                                hasPreciseLocation = hasPreciseLocation,
                                loadPreviewFix = loadPreviewFix,
                            )
                        }
                        GroupRulePicker(rule = rule, onRuleChange = { rule = it })
                        ShownByPicker(shownBy = shownBy, onChange = { shownBy = it })
                        GuestsField(allowGuests, onChange = { allowGuests = it })
                        AlertField(alertOnJoin, trimmedName, onChange = { alertOnJoin = it })
                    }
                    Footer(
                        rule = rule,
                        line = errorText ?: missing,
                        isError = errorText != null,
                        canCreate = missing == null && !isCreating,
                        isCreating = isCreating,
                        onCreate = { create { onCreate(draft()) } },
                    )
                }
            }
        }
    }

    conflictSessionId?.let { sessionId ->
        ActiveSessionDialog(
            onEndAndCreate = {
                conflictSessionId = null
                create { onEndThenCreate(sessionId, draft()) }
            },
            onDismiss = { conflictSessionId = null },
        )
    }
}

/** The tile preview, then Cancel and the title. */
@Composable
private fun Header(trimmedName: String, onCancel: () -> Unit) {
    val previewName = trimmedName.ifEmpty { NEW_GROUP_SAMPLE_NAME }
    Column(
        verticalArrangement = Arrangement.spacedBy(6.dp),
        modifier = Modifier.padding(start = 20.dp, end = 20.dp, bottom = 4.dp),
    ) {
        Text("On your start screen", style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(56.dp)
                .alpha(if (trimmedName.isEmpty()) 0.55f else 1f)
                // A picture of the tile, not the tile: no taps reach it.
                .pointerInput(Unit) {
                    awaitPointerEventScope {
                        while (true) awaitPointerEvent(PointerEventPass.Initial).changes.forEach { it.consume() }
                    }
                }
                .clearAndSetSemantics {
                    contentDescription = "Preview of the group's tile on your start screen: $previewName"
                },
        ) {
            GroupTile(
                groups = listOf(previewGroup(previewName)),
                span = TileSpan(x = 0, y = 0, w = 6, h = 1),
                onOpen = {},
                onOpenList = {},
            )
        }
        Box(modifier = Modifier.fillMaxWidth().padding(top = 6.dp), contentAlignment = Alignment.Center) {
            TextButton(onClick = onCancel, modifier = Modifier.align(Alignment.CenterStart)) { Text("Cancel") }
            Text(
                "New group",
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.semantics { heading() },
            )
        }
    }
}

/** Yours, so the tile shows as it will on the start screen. */
private fun previewGroup(name: String) = SessionMembership(
    sessionId = "new-group-preview",
    sessionName = name,
    inviteCode = "",
    role = "runner",
    displayName = "",
    isOwner = true,
)

@Composable
private fun NameField(name: String, onNameChange: (String) -> Unit) {
    // The name has the keyboard as soon as the sheet opens, since a name is the one thing it needs.
    val focus = remember { FocusRequester() }
    val focusManager = LocalFocusManager.current
    LaunchedEffect(Unit) { focus.requestFocus() }
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Text("Name", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
        OutlinedTextField(
            value = name,
            onValueChange = onNameChange,
            placeholder = { Text(NEW_GROUP_SAMPLE_NAME) },
            singleLine = true,
            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { focusManager.clearFocus() }),
            modifier = Modifier
                .fillMaxWidth()
                .focusRequester(focus)
                .semantics { contentDescription = "Name" },
        )
    }
}

@Composable
private fun LengthField(lengthHours: Int, rule: GroupRule, onLengthChange: (Int) -> Unit) {
    var menuOpen by remember { mutableStateOf(false) }
    // The end time follows the clock.
    var now by remember { mutableStateOf(ZonedDateTime.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            delay(60_000)
            now = ZonedDateTime.now()
        }
    }
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(
                "Ends after",
                style = MaterialTheme.typography.titleSmall,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.weight(1f),
            )
            Box {
                TextButton(onClick = { menuOpen = true }) {
                    Text(GROUP_LENGTH_OPTIONS.first { it.first == lengthHours }.second)
                    Icon(Icons.Filled.UnfoldMore, contentDescription = null, modifier = Modifier.size(18.dp))
                }
                DropdownMenu(expanded = menuOpen, onDismissRequest = { menuOpen = false }) {
                    GROUP_LENGTH_OPTIONS.forEach { (hours, label) ->
                        DropdownMenuItem(
                            text = { Text(label) },
                            onClick = {
                                onLengthChange(hours)
                                menuOpen = false
                            },
                        )
                    }
                }
            }
        }
        Text(
            "Ends ${endText(now, lengthHours)}. ${rule.afterEnd}",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
    }
}

/** "Sat 1:29 am" within a day, "Fri 18 Dec, 1:29 am" further out. */
private fun endText(now: ZonedDateTime, lengthHours: Int): String {
    val end = now.plusHours(lengthHours.toLong())
    val pattern = if (lengthHours < 24) "EEE h:mm a" else "EEE d MMM, h:mm a"
    return end.format(DateTimeFormatter.ofPattern(pattern)).replace("AM", "am").replace("PM", "pm")
}

@Composable
private fun GuestsField(allowGuests: Boolean, onChange: (Boolean) -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .toggleable(value = allowGuests, role = Role.Switch, onValueChange = onChange),
        ) {
            Text(
                "Let people without an account join",
                style = MaterialTheme.typography.titleSmall,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.weight(1f),
            )
            Spacer(Modifier.size(12.dp))
            // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
            Switch(checked = allowGuests, onCheckedChange = null)
        }
        Text(
            if (allowGuests) {
                "Anyone with the invite code can join, with just their initials. They only see this group."
            } else {
                "Off: joining the group needs an account."
            },
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
    }
}

@Composable
private fun AlertField(alertOnJoin: Boolean, trimmedName: String, onChange: (Boolean) -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .toggleable(value = alertOnJoin, role = Role.Switch, onValueChange = onChange),
        ) {
            Text(
                "Get a notification when someone joins (in app)",
                style = MaterialTheme.typography.titleSmall,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.weight(1f),
            )
            Spacer(Modifier.size(12.dp))
            // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
            Switch(checked = alertOnJoin, onCheckedChange = null)
        }
        Text(
            if (alertOnJoin) {
                "For example: \"Aroha joined ${trimmedName.ifEmpty { "your group" }}\". Several close together come as one."
            } else {
                "Off: you won't be told when people join."
            },
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
    }
}

/** Who sees you, what's missing (or what went wrong), and the button. */
@Composable
private fun Footer(
    rule: GroupRule,
    line: String?,
    isError: Boolean,
    canCreate: Boolean,
    isCreating: Boolean,
    onCreate: () -> Unit,
) {
    Column(verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.padding(bottom = 12.dp)) {
        HorizontalDivider()
        Row(
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            modifier = Modifier.padding(horizontal = 20.dp).padding(top = 4.dp),
        ) {
            Icon(
                Icons.Filled.Group,
                contentDescription = null,
                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(20.dp),
            )
            Text(rule.organiserSeesLine, style = MaterialTheme.typography.bodyMedium)
        }
        if (line != null) {
            Text(
                line,
                style = MaterialTheme.typography.bodySmall,
                fontWeight = FontWeight.SemiBold,
                color = if (isError) MaterialTheme.colorScheme.error else MissingOrange,
                textAlign = TextAlign.Center,
                modifier = Modifier.fillMaxWidth().padding(horizontal = 20.dp),
            )
        }
        Button(
            onClick = onCreate,
            enabled = canCreate,
            modifier = Modifier.fillMaxWidth().padding(horizontal = 20.dp).height(50.dp),
        ) {
            if (isCreating) {
                CircularProgressIndicator(
                    color = MaterialTheme.colorScheme.onPrimary,
                    strokeWidth = 2.dp,
                    modifier = Modifier.size(18.dp),
                )
                Spacer(Modifier.size(8.dp))
            }
            Text(if (isCreating) "Creating…" else "Create group", fontWeight = FontWeight.SemiBold)
        }
    }
}

private val MissingOrange = Color(0xFFE07800)

/** After creating: the invite code to share. Nobody sees anyone until they press Go. */
@Composable
private fun GroupCreated(group: SessionMembership, onDone: () -> Unit) {
    val context = LocalContext.current
    val dash = MaterialTheme.colorScheme.onSurfaceVariant
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(14.dp),
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .navigationBarsPadding()
            .padding(horizontal = 24.dp, vertical = 32.dp),
    ) {
        Icon(Icons.Filled.CheckCircle, contentDescription = null, tint = Color(0xFF34C759), modifier = Modifier.size(52.dp))
        Text(
            "Group created",
            style = MaterialTheme.typography.headlineSmall,
            fontWeight = FontWeight.Bold,
            modifier = Modifier.semantics { heading() },
        )
        Text(
            group.sessionName,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            textAlign = TextAlign.Center,
        )
        Text(
            "Invite code",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(top = 18.dp),
        )
        Text(
            group.inviteCode,
            fontFamily = FontFamily.Monospace,
            fontWeight = FontWeight.Bold,
            fontSize = 34.sp,
            letterSpacing = 4.sp,
            textAlign = TextAlign.Center,
            modifier = Modifier
                .fillMaxWidth()
                .drawBehind {
                    drawRoundRect(
                        color = dash,
                        cornerRadius = CornerRadius(14.dp.toPx()),
                        style = Stroke(
                            width = 2.dp.toPx(),
                            pathEffect = PathEffect.dashPathEffect(floatArrayOf(6.dp.toPx(), 4.dp.toPx())),
                        ),
                    )
                }
                .padding(vertical = 14.dp)
                .semantics { contentDescription = "Invite code ${group.inviteCode.toList().joinToString(" ")}" },
        )
        Button(
            onClick = { context.shareGroupInvite(group.inviteCode) },
            modifier = Modifier.fillMaxWidth().padding(top = 8.dp).height(50.dp),
        ) {
            Text("Share invite", fontWeight = FontWeight.SemiBold)
        }
        TextButton(onClick = onDone, modifier = Modifier.fillMaxWidth()) {
            Text("Done", fontWeight = FontWeight.SemiBold)
        }
        Text(
            "Nobody sees you until you press Go.",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(top = 8.dp),
        )
    }
}
