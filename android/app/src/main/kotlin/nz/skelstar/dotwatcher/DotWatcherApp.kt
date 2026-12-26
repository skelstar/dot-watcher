package nz.skelstar.dotwatcher

import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.viewmodel.compose.viewModel
import nz.skelstar.dotwatcher.nearby.NearbyOrganiser
import nz.skelstar.dotwatcher.nearby.EntryCodeActions
import nz.skelstar.dotwatcher.network.SessionMembership
import nz.skelstar.dotwatcher.network.UpdateRequiredState
import nz.skelstar.dotwatcher.ui.crew.CrewConfirmDialog
import nz.skelstar.dotwatcher.ui.UpdateRequiredScreen
import nz.skelstar.dotwatcher.ui.auth.AuthScreen
import nz.skelstar.dotwatcher.ui.map.MAP_PINS_FEATURE
import nz.skelstar.dotwatcher.ui.map.BackgroundLocationRequiredScreen
import nz.skelstar.dotwatcher.ui.map.CasualMapScreen
import nz.skelstar.dotwatcher.ui.map.LiveMapScreen
import nz.skelstar.dotwatcher.ui.map.ShareLocationSheet
import nz.skelstar.dotwatcher.ui.session.SessionScreen
import nz.skelstar.dotwatcher.ui.start.TILE_EDIT_FEATURE
import nz.skelstar.dotwatcher.ui.theme.DotWatcherTheme

/**
 * The whole flow: sign in -> create/join a session -> (runners only) share-location consent ->
 * live map. A single [Destination] state (owned by [AppViewModel]) drives which screen shows,
 * rather than androidx.navigation — the flow is strictly linear with no back-stack needs yet.
 * Revisit if Milestone 3 needs real back navigation (e.g. a session list with per-session detail).
 *
 * [UpdateRequiredState] is checked first and, once true, replaces this entire flow with
 * [UpdateRequiredScreen] regardless of [Destination] — matches iOS's `updateRequired` flag
 * showing `UpdateRequiredView` as a full-screen cover over whatever else was on screen.
 */
@Composable
fun DotWatcherApp(hasBackgroundLocationPermission: Boolean) {
    val viewModel: AppViewModel = viewModel()
    val appearance by viewModel.appearance.collectAsState()
    val isUpdateRequired by UpdateRequiredState.isUpdateRequired.collectAsState()
    if (isUpdateRequired) {
        val context = LocalContext.current
        DotWatcherTheme(darkTheme = appearance.isDark()) {
            UpdateRequiredScreen(onOpenPlayStore = {
                val intent = Intent(
                    Intent.ACTION_VIEW,
                    Uri.parse("https://play.google.com/store/apps/details?id=${context.packageName}"),
                )
                context.startActivity(intent)
            })
        }
        return
    }

    val destination by viewModel.destination.collectAsState()
    val authState by viewModel.authState.collectAsState()
    val sessionState by viewModel.sessionState.collectAsState()
    val crewState by viewModel.crew.state.collectAsState()
    val pendingAlertTap by viewModel.pendingAlertTap.collectAsState()
    val pendingJoinCode by viewModel.pendingJoinCode.collectAsState()
    // Read again when the screen changes (signing in or out) and when a guest makes a full account.
    val accountVersion by viewModel.accountVersion.collectAsState()
    val account = remember(accountVersion, destination) { viewModel.account }
    // Holding Go needs "all the time" location, as sharing in a session does.
    var casualNeedsLocationPermission by remember { mutableStateOf(false) }

    DotWatcherTheme(darkTheme = appearance.isDark()) {
        Surface(modifier = Modifier.fillMaxSize()) {
            when (val current = destination) {
                Destination.Auth -> AuthScreen(
                    state = authState,
                    onRegister = viewModel::register,
                    onLogin = viewModel::login,
                    joinState = sessionState,
                    onLookUpRace = viewModel::lookUpRaceAsGuest,
                    onJoinAsGuest = viewModel::joinAsGuest,
                    linkCode = pendingJoinCode,
                    onForgotPassword = viewModel::requestPasswordReset,
                )

                Destination.Restoring -> Box(
                    modifier = Modifier.fillMaxSize(),
                    contentAlignment = Alignment.Center,
                ) {
                    CircularProgressIndicator()
                }

                Destination.Session -> if (casualNeedsLocationPermission && !hasBackgroundLocationPermission) {
                    val context = LocalContext.current
                    BackgroundLocationRequiredScreen(
                        sessionName = "Casual",
                        onOpenSettings = {
                            context.startActivity(
                                Intent(
                                    Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                                    Uri.fromParts("package", context.packageName, null),
                                )
                            )
                        },
                        onSkip = { casualNeedsLocationPermission = false },
                    )
                } else SessionScreen(
                    state = sessionState,
                    onCreateGroup = viewModel::createGroup,
                    onEndGroupThenCreate = viewModel::endGroupThenCreate,
                    onJoinSession = viewModel::joinSession,
                    onLookUpInvite = viewModel::lookUpInvite,
                    onSignOut = viewModel::signOut,
                    account = account,
                    onDeleteAccount = viewModel::deleteAccount,
                    onMakeAccount = viewModel::makeAccount,
                    onAddEmail = viewModel::addEmail,
                    onSaveInitials = viewModel::setInitials,
                    blocks = viewModel.blocks,
                    appearance = appearance,
                    onAppearanceChange = viewModel::setAppearance,
                    crew = viewModel.crew,
                    casual = viewModel.casual,
                    events = viewModel.events,
                    groups = viewModel.groups,
                    onJoinNearby = viewModel::joinNearby,
                    onBackToMap = viewModel::backToCasualMap,
                    organiserActions = viewModel::organiserActions,
                    hasPreciseLocation = viewModel.hasPreciseLocation,
                    loadPreviewFix = viewModel::previewFix,
                    isTileTester = viewModel.repository.hasFeature(TILE_EDIT_FEATURE),
                    hasMapPins = viewModel.repository.hasFeature(MAP_PINS_FEATURE),
                    pendingAlertTap = pendingAlertTap,
                    onAlertTapHandled = viewModel::onAlertTapHandled,
                    linkCode = pendingJoinCode,
                    onLinkHandled = viewModel::consumeJoinLink,
                    onStartCasual = { duration ->
                        if (hasBackgroundLocationPermission) {
                            casualNeedsLocationPermission = false
                            viewModel.startCasual(duration)
                        } else {
                            casualNeedsLocationPermission = true
                        }
                    },
                )

                Destination.Casual -> CasualMapScreen(
                    repository = viewModel.repository,
                    casual = viewModel.casual,
                    crew = viewModel.crew,
                    appearance = appearance,
                    onAppearanceChange = viewModel::setAppearance,
                    onStop = viewModel::stopCasual,
                    groups = viewModel.groups,
                    onHome = viewModel::showStartScreen,
                    organiserActions = viewModel::organiserActions,
                    isGuest = account.isGuest,
                    onMakeAccount = viewModel::makeAccount,
                )

                // One branch for both, so the map is not rebuilt when the runner answers the share sheet.
                is Destination.Consent, is Destination.Map -> {
                    val membership = (current as? Destination.Consent)?.membership
                        ?: (current as Destination.Map).membership
                    val asking = current is Destination.Consent
                    if (asking && !hasBackgroundLocationPermission) {
                        // Background location isn't granted — sharing while backgrounded can't work,
                        // so explain why it's needed rather than offer a share sheet for a feature
                        // that can't function.
                        val context = LocalContext.current
                        BackgroundLocationRequiredScreen(
                            sessionName = membership.sessionName,
                            onOpenSettings = {
                                context.startActivity(
                                    Intent(
                                        Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                                        Uri.fromParts("package", context.packageName, null),
                                    )
                                )
                            },
                            onSkip = { viewModel.declineSharing(membership) },
                        )
                    } else {
                        SessionMapDestination(membership, asking, viewModel)
                    }
                }
            }

            // "Add X to your crew?" can come from a crew link on any screen once signed in, so it
            // lives here rather than on the start screen. Nobody is added until they tap Add.
            crewState.confirm?.let { confirm ->
                if (destination != Destination.Auth) CrewConfirmDialog(confirm, viewModel.crew)
            }
        }
    }
}

/** The session map, with the "share your location?" sheet over it until the runner answers. */
@Composable
private fun SessionMapDestination(membership: SessionMembership, asking: Boolean, viewModel: AppViewModel) {
    // The join-location controls belong to the organiser of a session made nearby in this run: only those
    // have a status.
    val nearbyStatuses by viewModel.nearbyStatuses.collectAsState()
    val meetingPoints by viewModel.nearbyMeetingPoints.collectAsState()
    val nearbyOrganiser = nearbyStatuses[membership.sessionId]?.let { status ->
        NearbyOrganiser(
            status = status,
            meetingPoint = meetingPoints[membership.sessionId],
            setJoinLocation = { radius -> viewModel.pingJoinLocation(membership.sessionId, radius) },
            stopShowing = { viewModel.stopShowingNearby(membership.sessionId) },
            endSession = { viewModel.endSession(membership) },
            entryCode = EntryCodeActions(
                load = { viewModel.loadEntryCode(membership.sessionId) },
                change = { code -> viewModel.changeEntryCode(membership.sessionId, code) },
            ),
        )
    }

    Box(modifier = Modifier.fillMaxSize()) {
        LiveMapScreen(
            membership = membership,
            repository = viewModel.repository,
            crew = viewModel.crew,
            onLeaveSession = { viewModel.leaveSession(membership) },
            nearbyOrganiser = nearbyOrganiser,
        )
        if (asking) {
            ShareLocationSheet(
                sessionName = membership.sessionName,
                onShare = { duration -> viewModel.startSharing(membership, duration) },
                onDecline = { viewModel.declineSharing(membership) },
            )
        }
    }
}
