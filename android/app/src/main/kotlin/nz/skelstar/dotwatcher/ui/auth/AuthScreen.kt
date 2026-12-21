package nz.skelstar.dotwatcher.ui.auth

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalClipboardManager
import kotlinx.coroutines.launch
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.util.UUID
import nz.skelstar.dotwatcher.AuthUiState
import nz.skelstar.dotwatcher.InviteLookup
import nz.skelstar.dotwatcher.SessionUiState
import nz.skelstar.dotwatcher.groups.RaceEntry
import nz.skelstar.dotwatcher.ui.nearby.NearbyJoinSheet
import nz.skelstar.dotwatcher.ui.session.JoinSessionDialog
import nz.skelstar.dotwatcher.ui.CodeBoxField
import nz.skelstar.dotwatcher.ui.GroupDivider
import nz.skelstar.dotwatcher.ui.GroupedCard
import nz.skelstar.dotwatcher.ui.InitialsDot
import nz.skelstar.dotwatcher.ui.map.RunnerColorPalette

private val EMAIL_PATTERN = Regex("""^[^@\s]+@[^@\s]+\.[^@\s]+$""")

/**
 * The invite code in pasted text (.ai/plans/scan-and-run.md): a `/join/{CODE}` link, as the race's web page copies it,
 * or the six characters on their own. Null when it's neither. Matches iOS's `InviteLink.code(fromPasted:)`.
 */
internal fun inviteCodeFromPasted(text: String): String? = nz.skelstar.dotwatcher.groups.JoinLink.codeFromPasted(text)

/**
 * Sign-in/sign-up screen: [POST /auth/register] and [POST /auth/login]
 * (repo root README.md, "Auth model"). A runner needs an account before they can create or
 * join a session — this is always the first screen for a signed-out user.
 *
 * Laid out to match the real iOS "Account" screen (media-files/Simulator Screenshot ... 16.18.44
 * / 16.19.15.png): a large left-aligned title, a segmented Sign In/Create toggle at the top of a
 * grouped card, borderless fields with dividers between them inside that card, then a full-width
 * action button below the card.
 */
@Composable
fun AuthScreen(
    state: AuthUiState,
    onRegister: (username: String, password: String, displayName: String) -> Unit,
    onLogin: (username: String, password: String) -> Unit,
    /** Joining a race without an account (.ai/plans/scan-and-run.md): [onLookUpRace] finds the group by its code,
     *  then the guest join sheet calls [onJoinAsGuest]; [joinState] is what that join came to. */
    joinState: SessionUiState = SessionUiState.Idle,
    onLookUpRace: (suspend (code: String) -> InviteLookup)? = null,
    onJoinAsGuest: (code: String, requestId: String, initials: String?, entry: RaceEntry?) -> Unit = { _, _, _, _ -> },
    /** A `/join/` link that arrived while signed out (.ai/plans/scan-and-run.md, step 5): looked up as if typed. It
     *  stays pending for the start screen, for after signing in when the group needs an account. */
    linkCode: String? = null,
    /** "Forgot your password?" (.ai/plans/password-reset.md): asks the server to email a reset link; the callback gets
     *  null once it's been asked, else words for what went wrong. */
    onForgotPassword: (email: String, onDone: (String?) -> Unit) -> Unit = { _, onDone -> onDone(null) },
) {
    var isRegisterMode by remember { mutableStateOf(false) }
    var showForgotPassword by remember { mutableStateOf(false) }
    var showRaceCode by remember { mutableStateOf(false) }
    var raceCandidate by remember { mutableStateOf<InviteLookup.Found?>(null) }
    var guestJoinAttempted by remember { mutableStateOf(false) }
    // First launch (.ai/plans/scan-and-run.md): a code copied on the race's web page, pasted. The clipboard is read
    // only when Paste is tapped.
    var pasteError by remember { mutableStateOf<String?>(null) }
    var pasteLooking by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    val clipboard = LocalClipboardManager.current
    LaunchedEffect(linkCode) {
        val code = linkCode ?: return@LaunchedEffect
        val lookUp = onLookUpRace ?: return@LaunchedEffect
        pasteError = null
        when (val result = lookUp(code)) {
            is InviteLookup.Found -> {
                guestJoinAttempted = false
                raceCandidate = result
            }
            is InviteLookup.Failed -> pasteError = result.message
        }
    }
    var username by remember { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    var displayName by remember { mutableStateOf("") }
    val isValidEmail = EMAIL_PATTERN.matches(username.trim())

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(24.dp),
    ) {
        Spacer(modifier = Modifier.height(32.dp))
        Text(text = "Account", style = MaterialTheme.typography.headlineLarge)
        Spacer(modifier = Modifier.height(24.dp))

        if (onLookUpRace != null) {
            Text(
                text = "Joining a group?",
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(start = 16.dp, bottom = 6.dp),
            )
            GroupedCard(modifier = Modifier.fillMaxWidth()) {
                CardActionRow(
                    text = if (pasteLooking) "Looking…" else "Paste a group code",
                    enabled = state !is AuthUiState.Loading && !pasteLooking,
                    onClick = {
                        pasteError = null
                        val code = clipboard.getText()?.text?.let(::inviteCodeFromPasted)
                        if (code == null) {
                            pasteError = "There's no group code to paste. Copy it again on the race's web page, or enter it below."
                        } else {
                            pasteLooking = true
                            scope.launch {
                                when (val result = onLookUpRace(code)) {
                                    is InviteLookup.Found -> {
                                        guestJoinAttempted = false
                                        raceCandidate = result
                                    }
                                    is InviteLookup.Failed -> pasteError = result.message
                                }
                                pasteLooking = false
                            }
                        }
                    },
                )
                GroupDivider()
                CardActionRow(text = "Enter a code", enabled = state !is AuthUiState.Loading, onClick = { showRaceCode = true })
            }
            pasteError?.let {
                Text(
                    text = it,
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.error,
                    modifier = Modifier.padding(start = 16.dp, top = 6.dp),
                )
            }
            Text(
                text = "No account needed. Or scan the poster again with your Camera app.",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(start = 16.dp, top = 6.dp, bottom = 20.dp),
            )
            Text(
                text = if (isRegisterMode) "Make an account" else "I already have an account",
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(start = 16.dp, bottom = 6.dp),
            )
        }

        GroupedCard(modifier = Modifier.fillMaxWidth()) {
            // Inactive segment colors match the card's own gray fill (rather than Material3's
            // default `colorScheme.surface`, an off-white that would paint a visibly
            // mismatched rectangle over the card) — only the active segment stands out as white,
            // matching the iOS screenshot's toggle.
            val segmentColors = SegmentedButtonDefaults.colors(
                inactiveContainerColor = Color.Transparent,
                disabledInactiveContainerColor = Color.Transparent,
            )
            SingleChoiceSegmentedButtonRow(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(12.dp),
            ) {
                SegmentedButton(
                    selected = !isRegisterMode,
                    onClick = { isRegisterMode = false },
                    shape = SegmentedButtonDefaults.itemShape(index = 0, count = 2),
                    colors = segmentColors,
                ) {
                    Text("Sign In")
                }
                SegmentedButton(
                    selected = isRegisterMode,
                    onClick = { isRegisterMode = true },
                    shape = SegmentedButtonDefaults.itemShape(index = 1, count = 2),
                    colors = segmentColors,
                ) {
                    Text("Create")
                }
            }
            GroupDivider()

            BorderlessField(
                value = username,
                onValueChange = { username = it },
                placeholder = if (isRegisterMode) "Email address" else "Username or email",
                keyboardType = if (isRegisterMode) KeyboardType.Email else KeyboardType.Text,
            )
            if (isRegisterMode && username.isNotBlank() && !isValidEmail) {
                Text(
                    text = "Enter a valid email address",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.error,
                    modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp),
                )
            }
            GroupDivider()
            BorderlessField(
                value = password,
                onValueChange = { password = it },
                placeholder = "Password",
                visualTransformation = PasswordVisualTransformation(),
            )
            if (!isRegisterMode) {
                TextButton(
                    onClick = { showForgotPassword = true },
                    modifier = Modifier.padding(start = 4.dp),
                ) {
                    Text("Forgot your password?", style = MaterialTheme.typography.bodySmall)
                }
            }

            if (isRegisterMode) {
                GroupDivider()
                Column(modifier = Modifier.padding(16.dp)) {
                    Text(
                        text = "Your initials",
                        style = MaterialTheme.typography.labelMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    Spacer(modifier = Modifier.height(8.dp))
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        CodeBoxField(
                            value = displayName,
                            onValueChange = { displayName = it },
                            length = 2,
                            lettersOnly = true,
                        )
                        Spacer(modifier = Modifier.width(16.dp))
                        InitialsDot(initials = displayName)
                    }
                    Spacer(modifier = Modifier.height(8.dp))
                    Text(
                        text = "Other people see these initials on your dot on the map.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }

        Spacer(modifier = Modifier.height(16.dp))

        when (state) {
            is AuthUiState.Loading -> CircularProgressIndicator(modifier = Modifier.padding(bottom = 16.dp))
            is AuthUiState.Error -> Text(
                text = state.message,
                color = MaterialTheme.colorScheme.error,
                modifier = Modifier.padding(bottom = 16.dp),
            )
            AuthUiState.Idle -> Unit
        }

        GroupedCard(modifier = Modifier.fillMaxWidth()) {
            CardActionRow(
                text = if (isRegisterMode) "Create Account" else "Sign In",
                enabled = state !is AuthUiState.Loading && username.isNotBlank() && password.isNotBlank() &&
                    (!isRegisterMode || (displayName.length == 2 && isValidEmail)),
                onClick = {
                    if (isRegisterMode) {
                        onRegister(username, password, displayName)
                    } else {
                        onLogin(username, password)
                    }
                },
            )
        }
    }

    if (showForgotPassword) {
        ForgotPasswordDialog(
            initialEmail = username,
            onSubmit = onForgotPassword,
            onDismiss = { showForgotPassword = false },
        )
    }

    if (showRaceCode && onLookUpRace != null) {
        JoinSessionDialog(
            onLookUp = onLookUpRace,
            onFound = { found ->
                showRaceCode = false
                guestJoinAttempted = false
                raceCandidate = found
            },
            onCancel = { showRaceCode = false },
        )
    }

    raceCandidate?.let { found ->
        // One per sheet, kept for its retries: a second tap after a lost reply finds the guest account the first made.
        val requestId = remember(found.code) { UUID.randomUUID().toString() }
        NearbyJoinSheet(
            event = found.event,
            state = if (guestJoinAttempted) joinState else SessionUiState.Idle,
            onJoin = { _, _ -> },
            onDismiss = { raceCandidate = null },
            onEnterAnotherCode = {
                raceCandidate = null
                showRaceCode = true
            },
            onJoinAsGuest = { initials, entry ->
                guestJoinAttempted = true
                onJoinAsGuest(found.code, requestId, initials, entry)
            },
            onHaveAccount = {
                raceCandidate = null
                isRegisterMode = false
            },
        )
    }
}

/** A field with no visible border/outline/fill, matching the iOS screenshot's plain
 *  underlined-row look inside a [GroupedCard] — a fully transparent container so the card's own
 *  background shows through, rather than Material3's [TextField] default container color (which
 *  would otherwise paint a visibly different-colored rectangle over the card's fill). */
@Composable
private fun BorderlessField(
    value: String,
    onValueChange: (String) -> Unit,
    placeholder: String,
    visualTransformation: VisualTransformation = VisualTransformation.None,
    keyboardType: KeyboardType = KeyboardType.Text,
) {
    TextField(
        value = value,
        onValueChange = onValueChange,
        placeholder = { Text(placeholder) },
        singleLine = true,
        visualTransformation = visualTransformation,
        keyboardOptions = KeyboardOptions(keyboardType = keyboardType),
        colors = TextFieldDefaults.colors(
            focusedContainerColor = Color.Transparent,
            unfocusedContainerColor = Color.Transparent,
            focusedIndicatorColor = Color.Transparent,
            unfocusedIndicatorColor = Color.Transparent,
        ),
        modifier = Modifier.fillMaxWidth(),
    )
}

/** A left-aligned text "button" styled as a plain row, matching iOS's blue-text action rows
 *  (e.g. "Create Account", "Privacy Policy") inside a grouped card, rather than Material3's
 *  pill-shaped [androidx.compose.material3.Button]. */
@Composable
private fun CardActionRow(text: String, enabled: Boolean, onClick: () -> Unit) {
    TextButton(
        onClick = onClick,
        enabled = enabled,
        modifier = Modifier.fillMaxWidth(),
    ) {
        Text(
            text = text,
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 4.dp),
        )
    }
}
