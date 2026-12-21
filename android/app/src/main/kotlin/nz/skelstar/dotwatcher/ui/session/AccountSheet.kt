package nz.skelstar.dotwatcher.ui.session

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.AccountInfo
import nz.skelstar.dotwatcher.blocks.BlocksModel
import nz.skelstar.dotwatcher.crew.MAX_NICKNAME_LENGTH
import nz.skelstar.dotwatcher.ui.InitialsDot

private const val INITIALS_LENGTH = 2

/**
 * What the account icon opens when you're signed in: who you are (initials, crew name, blocked
 * users), with Sign out and Delete account. App preferences live in [SettingsSheet]. Tapping the
 * icon used to sign you out on the spot, which dropped you on the sign-in screen with no way back.
 * Mirrors the signed-in half of iOS's `AuthSheet`.
 *
 * Deleting the account is permanent (it also deletes the sessions you own, server-side), so it
 * takes a confirmation, and a failure leaves you signed in with the reason shown.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AccountSheet(
    account: AccountInfo,
    onSignOut: () -> Unit,
    onDeleteAccount: (onError: (String) -> Unit) -> Unit,
    onSaveInitials: (String) -> Unit,
    blocks: BlocksModel,
    onDismiss: () -> Unit,
    /** Crew: the name the person's crew sees. Only offered once the server has crew. */
    showNickname: Boolean = false,
    nickname: String? = null,
    nicknameError: String? = null,
    onSaveNickname: (String) -> Unit = {},
    onEditNickname: () -> Unit = {},
    /** A guest: opens "Make an account" (.ai/plans/scan-and-run.md, step 6). */
    onMakeAccount: () -> Unit = {},
    /** A full account without a confirmed email: opens "Add your email" or "Confirm your email". */
    onAddEmail: () -> Unit = {},
) {
    var nicknameDraft by remember(nickname) { mutableStateOf(nickname.orEmpty()) }
    var confirmDelete by remember { mutableStateOf(false) }
    var deleting by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var showBlocked by remember { mutableStateOf(false) }
    var savedInitials by remember(account.displayName) { mutableStateOf(account.displayName) }
    var initialsDraft by remember(account.displayName) { mutableStateOf(account.displayName) }

    ModalBottomSheet(onDismissRequest = { if (!deleting) onDismiss() }) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(start = 24.dp, end = 24.dp, bottom = 32.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text("Account", style = MaterialTheme.typography.titleLarge)

            // A guest (joined a race without an account, .ai/plans/scan-and-run.md): no username, initials, crew name or
            // sign out, since a guest account has no password to sign back in with. They can delete their data now.
            if (account.isGuest) {
                // No initials dot: in a race shown by number it would cut "214" to two characters.
                Column {
                    Text(text = "No account", style = MaterialTheme.typography.titleMedium)
                    Text(
                        text = "Shown as ${account.displayName}. Your details and where you went are deleted 30 days after your group ends, unless you make an account.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    TextButton(onClick = onMakeAccount) { Text("Make an account") }
                }
            } else {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    InitialsDot(initials = savedInitials)
                    Spacer(modifier = Modifier.width(16.dp))
                    Column {
                        Text(
                            text = account.username ?: "Signed in",
                            style = MaterialTheme.typography.titleMedium,
                        )
                        Text(
                            text = "Other people see these initials on your dot.",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                        )
                    }
                }

                if (account.needsEmail) {
                    Column {
                        Text(
                            text = "So you can reset your password if you forget it.",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                        )
                        TextButton(onClick = onAddEmail) {
                            Text(if (account.email != null) "Confirm your email" else "Add your email")
                        }
                    }
                } else if (account.email != null) {
                    Text(
                        text = account.email,
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }

                OutlinedTextField(
                    value = initialsDraft,
                    onValueChange = { input ->
                        initialsDraft = input.filter { it.isLetter() }.take(INITIALS_LENGTH).uppercase()
                    },
                    label = { Text("Initials") },
                    singleLine = true,
                    supportingText = { Text("Sent when you start or join a session. Signing in again resets them.") },
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedButton(
                    onClick = {
                        onSaveInitials(initialsDraft)
                        savedInitials = initialsDraft
                    },
                    enabled = !deleting && initialsDraft.length == INITIALS_LENGTH && initialsDraft != savedInitials,
                    modifier = Modifier.fillMaxWidth(),
                ) { Text("Save initials") }

                if (showNickname) {
                    OutlinedTextField(
                        value = nicknameDraft,
                        onValueChange = {
                            if (it.length <= MAX_NICKNAME_LENGTH) {
                                nicknameDraft = it.replace("\n", "")
                                onEditNickname()
                            }
                        },
                        label = { Text("Name your crew sees") },
                        singleLine = true,
                        isError = nicknameError != null,
                        supportingText = {
                            Text(nicknameError ?: "Shown to people in your crew. Leave blank to show your initials.")
                        },
                        modifier = Modifier.fillMaxWidth(),
                    )
                    OutlinedButton(
                        onClick = { onSaveNickname(nicknameDraft) },
                        enabled = !deleting && nicknameDraft.trim() != nickname.orEmpty(),
                        modifier = Modifier.fillMaxWidth(),
                    ) { Text("Save name") }
                }
            }

            OutlinedButton(
                onClick = { showBlocked = true },
                modifier = Modifier.fillMaxWidth(),
            ) { Text("Blocked users") }

            if (!account.isGuest) {
                OutlinedButton(
                    onClick = onSignOut,
                    enabled = !deleting,
                    modifier = Modifier.fillMaxWidth(),
                ) { Text("Sign out") }
            }

            if (deleting) {
                CircularProgressIndicator()
            } else {
                TextButton(
                    onClick = { confirmDelete = true },
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(if (account.isGuest) "Delete my data now" else "Delete account", color = MaterialTheme.colorScheme.error)
                }
            }

            error?.let {
                Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyMedium)
            }
        }
    }

    if (showBlocked) {
        BlockedUsersSheet(blocks = blocks, onDismiss = { showBlocked = false })
    }

    if (confirmDelete) {
        AlertDialog(
            onDismissRequest = { confirmDelete = false },
            title = { Text(if (account.isGuest) "Delete your data now?" else "Delete your account?") },
            text = {
                Text(
                    if (account.isGuest) {
                        "This removes you from your race and deletes where you went. It can't be undone."
                    } else {
                        "This permanently deletes your account and any sessions you own. It can't be undone."
                    }
                )
            },
            confirmButton = {
                TextButton(onClick = {
                    confirmDelete = false
                    deleting = true
                    error = null
                    onDeleteAccount { message ->
                        deleting = false
                        error = (if (account.isGuest) "Couldn't delete your data: " else "Couldn't delete your account: ") + message
                    }
                }) { Text("Delete", color = MaterialTheme.colorScheme.error) }
            },
            dismissButton = { TextButton(onClick = { confirmDelete = false }) { Text("Cancel") } },
        )
    }
}
