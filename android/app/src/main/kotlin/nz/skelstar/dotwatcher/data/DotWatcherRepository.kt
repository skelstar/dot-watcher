package nz.skelstar.dotwatcher.data

import nz.skelstar.dotwatcher.groups.GroupRule
import nz.skelstar.dotwatcher.groups.GroupShownBy
import nz.skelstar.dotwatcher.groups.RaceEntry
import nz.skelstar.dotwatcher.network.CreateMapPinRequest
import nz.skelstar.dotwatcher.network.MapMessagePin
import nz.skelstar.dotwatcher.network.InviteDetails
import nz.skelstar.dotwatcher.network.AuthenticatedUser
import nz.skelstar.dotwatcher.network.GuestJoinRequest
import nz.skelstar.dotwatcher.network.GuestJoinResponse
import nz.skelstar.dotwatcher.network.AlertOnJoinBody
import nz.skelstar.dotwatcher.network.AllowGuestsBody
import nz.skelstar.dotwatcher.network.AlertSeenRequest
import nz.skelstar.dotwatcher.network.AppActivityRequest
import nz.skelstar.dotwatcher.network.BlockedUser
import nz.skelstar.dotwatcher.network.TakeAlertsResponse
import nz.skelstar.dotwatcher.location.SERVER_ALERTS_FEATURE
import nz.skelstar.dotwatcher.location.ServerAlerts
import nz.skelstar.dotwatcher.network.CasualLiveResponse
import nz.skelstar.dotwatcher.network.EntryCodeBody
import nz.skelstar.dotwatcher.network.SessionRunner
import nz.skelstar.dotwatcher.network.CasualSettings
import nz.skelstar.dotwatcher.network.CasualWatchLinkResponse
import nz.skelstar.dotwatcher.network.NearbyEvent
import nz.skelstar.dotwatcher.network.CasualStartResponse
import nz.skelstar.dotwatcher.network.CreateSessionRequest
import nz.skelstar.dotwatcher.network.CrewCode
import nz.skelstar.dotwatcher.network.CrewCodePreview
import nz.skelstar.dotwatcher.network.CrewFindingRequest
import nz.skelstar.dotwatcher.network.CrewFindingState
import nz.skelstar.dotwatcher.network.CrewMember
import nz.skelstar.dotwatcher.network.CrewOverview
import nz.skelstar.dotwatcher.network.DotWatcherApi
import nz.skelstar.dotwatcher.network.JoinNearbyRequest
import nz.skelstar.dotwatcher.network.JoinSessionRequest
import nz.skelstar.dotwatcher.network.NearbyStatus
import nz.skelstar.dotwatcher.network.UpdateNearbyRequest
import nz.skelstar.dotwatcher.location.Fix
import nz.skelstar.dotwatcher.nearby.NearbyCreate
import nz.skelstar.dotwatcher.network.LocationPostResponse
import nz.skelstar.dotwatcher.network.LocationUpdate
import nz.skelstar.dotwatcher.network.AddEmailRequest
import nz.skelstar.dotwatcher.network.AddEmailResponse
import nz.skelstar.dotwatcher.network.LoginRequest
import nz.skelstar.dotwatcher.network.PasswordResetRequest
import nz.skelstar.dotwatcher.network.ProfileResponse
import nz.skelstar.dotwatcher.network.RegisterRequest
import nz.skelstar.dotwatcher.network.RunnerPosition
import nz.skelstar.dotwatcher.network.SessionMembership
import nz.skelstar.dotwatcher.network.UpdateCasualSettingsRequest
import nz.skelstar.dotwatcher.network.UpdateProfileRequest
import nz.skelstar.dotwatcher.network.bearer
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.ResponseBody
import okhttp3.ResponseBody.Companion.toResponseBody
import retrofit2.Response

/**
 * Thin wrapper around [DotWatcherApi] that fills in the bearer token from [AuthTokenStore] on
 * every authenticated call, so screens/ViewModels never handle the header directly.
 */
class DotWatcherRepository(
    private val api: DotWatcherApi,
    private val tokenStore: AuthTokenStore,
    // Null where nothing shows the palette (the tracking service).
    private val paletteStore: PaletteStore? = null,
) {
    /** Who is signed in, for the account sheet. */
    val username: String? get() = tokenStore.username
    val displayName: String? get() = tokenStore.displayName

    /** A full account without a confirmed email, so it can't reset its password (.ai/plans/password-reset.md). */
    val needsEmail: Boolean get() = tokenStore.needsEmail

    /** The address on file, confirmed or not; null when none. */
    val email: String? get() = tokenStore.email

    /** Changes the initials this phone sends when creating or joining a session, as iOS does: it is not
     *  an account change, so the server's own copy (crew and casual dots) is untouched, and the next
     *  sign-in puts the account's initials back. */
    fun setDisplayName(initials: String) {
        tokenStore.displayName = initials
    }

    suspend fun register(username: String, password: String, displayName: String): Response<Unit> {
        val response = api.register(RegisterRequest(username, password, displayName))
        response.body()?.let { auth -> saveSignIn(auth.accessToken, auth.user) }
        return stripBody(response)
    }

    suspend fun login(username: String, password: String): Response<Unit> {
        val response = api.login(LoginRequest(username, password))
        response.body()?.let { auth -> saveSignIn(auth.accessToken, auth.user) }
        return stripBody(response)
    }

    /** A guest makes a full account (.ai/plans/scan-and-run.md, step 6), and this signs in with its new token. */
    suspend fun makeAccount(username: String, password: String, displayName: String): Response<Unit> {
        val response = api.makeAccount(bearer(requireToken()), RegisterRequest(username, password, displayName))
        response.body()?.let { auth -> saveSignIn(auth.accessToken, auth.user) }
        return stripBody(response)
    }

    /** Signed in with a guest account (joined a race without signing up). */
    val isGuest: Boolean get() = tokenStore.isGuest

    /**
     * Joins a race without an account (.ai/plans/scan-and-run.md): the server makes a guest account and joins in one
     * step, and this signs in with it. [requestId] is the join sheet's, kept for its retries.
     */
    suspend fun joinAsGuest(
        inviteCode: String, requestId: String, initials: String?, entry: RaceEntry?,
    ): Response<GuestJoinResponse> {
        val response = api.joinAsGuest(
            GuestJoinRequest(inviteCode.trim().uppercase(), requestId, initials, entry?.number, entry?.nameToSend))
        response.body()?.let { reply -> saveSignIn(reply.accessToken, reply.user) }
        return response
    }

    private fun saveSignIn(accessToken: String, user: AuthenticatedUser) {
        tokenStore.accessToken = accessToken
        tokenStore.userId = user.userId
        tokenStore.displayName = user.displayName
        tokenStore.username = user.username
        tokenStore.isGuest = user.isGuest
        tokenStore.needsEmail = user.needsEmail
        tokenStore.email = user.email
        user.features?.let { tokenStore.features = it }
        paletteStore?.save(user.config)
    }

    /** "Forgot your password?": asks the server to email a reset link. It answers 202 whether or not an account has the
     *  address, so a success here only means "asked". */
    suspend fun requestPasswordReset(email: String): Response<Unit> = api.requestPasswordReset(PasswordResetRequest(email))

    /** Adds an email address to the account and has the server send the link that confirms it. What's on file is saved
     *  at once, so the account sheet says "Confirm" rather than "Add" until the link has been used. */
    suspend fun addEmail(email: String): Response<AddEmailResponse> {
        val response = api.addEmail(bearer(requireToken()), AddEmailRequest(email))
        response.body()?.let { reply ->
            tokenStore.email = reply.email
            tokenStore.needsEmail = !reply.confirmed
        }
        return response
    }

    suspend fun reportAppActivity(kind: String): Response<Unit> =
        api.reportAppActivity(bearer(requireToken()), AppActivityRequest(kind))

    /** Fetches the account and saves its palette (for the next launch) and its features. A failed request
     *  changes nothing. */
    suspend fun refreshPalette() {
        val response = api.getMe(bearer(requireToken()))
        response.body()?.let { user ->
            paletteStore?.save(user.config)
            user.features?.let { tokenStore.features = it }
            // A link opened in the browser changes this behind the app's back.
            if (user.userId == tokenStore.userId) {
                tokenStore.needsEmail = user.needsEmail
                tokenStore.email = user.email
            }
            ServerAlerts.handle(this, user.alerts)
        }
    }

    /** The server sends notifications ("server-alerts"), so the phone takes them from it and doesn't work out crew
     *  alerts itself. Without it (an older server), [nz.skelstar.dotwatcher.location.CrewOutAlerts] carries on. */
    val hasServerAlerts: Boolean get() = hasFeature(SERVER_ALERTS_FEATURE)

    suspend fun takeAlerts(): Response<TakeAlertsResponse> = api.takeAlerts(bearer(requireToken()))

    suspend fun reportAlert(id: String, seen: String): Response<Unit> =
        api.alertSeen(id, bearer(requireToken()), AlertSeenRequest(seen))

    suspend fun getAlertOnJoin(sessionId: String): Response<AlertOnJoinBody> =
        api.getAlertOnJoin(sessionId, bearer(requireToken()))

    suspend fun setAlertOnJoin(sessionId: String, enabled: Boolean): Response<AlertOnJoinBody> =
        api.setAlertOnJoin(sessionId, bearer(requireToken()), AlertOnJoinBody(enabled))

    suspend fun getAllowGuests(sessionId: String): Response<AllowGuestsBody> =
        api.getAllowGuests(sessionId, bearer(requireToken()))

    suspend fun setAllowGuests(sessionId: String, enabled: Boolean): Response<AllowGuestsBody> =
        api.setAllowGuests(sessionId, bearer(requireToken()), AllowGuestsBody(enabled))

    /** Whether the account has [feature] (e.g. "map-pins"), as the server last said. */
    fun hasFeature(feature: String): Boolean = feature in tokenStore.features

    suspend fun logout() {
        val token = tokenStore.accessToken
        if (token != null) {
            runCatching { api.logout(bearer(token)) }
        }
        tokenStore.clear()
    }

    /** Permanently deletes the caller's account (`DELETE /me`, which cascades to the sessions they
     *  own). Clears the stored token only on success, so a failed delete leaves them signed in. */
    suspend fun deleteAccount(): Response<Unit> {
        val token = requireToken()
        val response = api.deleteAccount(bearer(token))
        if (response.isSuccessful) tokenStore.clear()
        return response
    }

    suspend fun createSession(
        sessionName: String?,
        displayName: String?,
        nearby: NearbyCreate? = null,
        entryCode: String? = null,
        alertOnJoin: Boolean = false,
        maxLengthHours: Int? = null,
        rule: GroupRule = GroupRule.Everyone,
        shownBy: GroupShownBy = GroupShownBy.Initials,
        allowGuests: Boolean = false,
    ): Response<SessionMembership> {
        val token = requireToken()
        val request = CreateSessionRequest(
            sessionName = sessionName,
            displayName = displayName,
            maxLengthHours = maxLengthHours,
            visibility = rule.serverValue.takeIf { rule != GroupRule.Everyone },
            shownBy = shownBy.serverValue.takeIf { shownBy != GroupShownBy.Initials },
            nearby = nearby?.let { true },
            nearbyRadiusMeters = nearby?.radiusMeters,
            latitude = nearby?.fix?.latitude,
            longitude = nearby?.fix?.longitude,
            accuracy = nearby?.fix?.accuracyMetres,
            entryCode = entryCode?.takeIf { nearby != null },
            alertOnJoin = alertOnJoin.takeIf { it },
            allowGuests = allowGuests.takeIf { it },
        )
        return api.createSession(bearer(token), request)
    }

    suspend fun joinSession(
        inviteCode: String,
        displayName: String?,
        role: String = "runner",
        entry: RaceEntry? = null,
    ): Response<SessionMembership> {
        val token = requireToken()
        return api.joinSession(
            inviteCode, bearer(token), JoinSessionRequest(displayName, role, entry?.number, entry?.nameToSend))
    }

    /** A group's public details by its code, for the join sheet. No sign-in needed. */
    suspend fun getInviteDetails(inviteCode: String): Response<InviteDetails> =
        api.getInviteDetails(inviteCode.trim().uppercase())

    suspend fun postLocation(
        sessionId: String,
        latitude: Double,
        longitude: Double,
        heading: Double?,
        timestamp: String,
        batteryLevel: Int? = null,
        nextExpectedAt: String? = null,
    ): Response<LocationPostResponse> {
        val token = requireToken()
        val update = LocationUpdate(
            sessionId = sessionId,
            latitude = latitude,
            longitude = longitude,
            heading = heading,
            timestamp = timestamp,
            batteryLevel = batteryLevel,
            nextExpectedAt = nextExpectedAt,
        )
        return api.postLocation(bearer(token), update)
    }

    suspend fun getLatestPositions(sessionId: String): Response<List<List<RunnerPosition>>> {
        val token = requireToken()
        return api.getLatestPositions(sessionId, bearer(token))
    }

    /** The caller's active (not left) memberships — used to restore the session on relaunch. */
    suspend fun getMySessions(): Response<List<SessionMembership>> {
        val token = requireToken()
        return api.getMySessions(bearer(token))
    }

    suspend fun leaveSession(sessionId: String): Response<Unit> {
        val token = requireToken()
        return api.leaveSession(sessionId, bearer(token))
    }

    // --- Blocking ----------------------------------------------------------------------

    suspend fun getSessionRunners(sessionId: String): Response<List<SessionRunner>> =
        api.getSessionRunners(sessionId, bearer(requireToken()))

    suspend fun getBlockedUsers(): Response<List<BlockedUser>> = api.getBlockedUsers(bearer(requireToken()))

    suspend fun blockUser(userId: String): Response<Unit> = api.blockUser(userId, bearer(requireToken()))

    suspend fun unblockUser(userId: String): Response<Unit> = api.unblockUser(userId, bearer(requireToken()))

    // --- Crew --------------------------------------------------------------------------

    suspend fun getCrew(): Response<CrewOverview> = api.getCrew(bearer(requireToken()))

    suspend fun removeCrewMember(userId: String): Response<Unit> =
        api.removeCrewMember(userId, bearer(requireToken()))

    suspend fun createCrewCode(): Response<CrewCode> = api.createCrewCode(bearer(requireToken()))

    suspend fun getCrewCodes(): Response<List<CrewCode>> = api.getCrewCodes(bearer(requireToken()))

    suspend fun revokeCrewCode(code: String): Response<Unit> =
        api.revokeCrewCode(code, bearer(requireToken()))

    suspend fun previewCrewCode(code: String): Response<CrewCodePreview> =
        api.previewCrewCode(code, bearer(requireToken()))

    suspend fun redeemCrewCode(code: String): Response<CrewMember> =
        api.redeemCrewCode(code, bearer(requireToken()))

    suspend fun startCrewFinding(fix: Fix): Response<CrewFindingState> =
        api.startCrewFinding(CrewFindingRequest(fix.latitude, fix.longitude, fix.accuracyMetres), bearer(requireToken()))

    suspend fun refreshCrewFinding(fix: Fix): Response<CrewFindingState> =
        api.refreshCrewFinding(CrewFindingRequest(fix.latitude, fix.longitude, fix.accuracyMetres), bearer(requireToken()))

    suspend fun stopCrewFinding(): Response<Unit> = api.stopCrewFinding(bearer(requireToken()))

    suspend fun acceptCrewFinding(id: String): Response<CrewFindingState> =
        api.acceptCrewFinding(id, bearer(requireToken()))

    // --- Casual ------------------------------------------------------------------------

    suspend fun casualStart(): Response<CasualStartResponse> = api.casualStart(bearer(requireToken()))

    suspend fun casualStop(): Response<Unit> = api.casualStop(bearer(requireToken()))

    /** Also takes any server notifications the reply says are waiting. */
    suspend fun casualLive(): Response<CasualLiveResponse> {
        val response = api.casualLive(bearer(requireToken()))
        if (hasServerAlerts) ServerAlerts.handle(this, response.body()?.alerts)
        return response
    }

    suspend fun createCasualWatchLink(): Response<CasualWatchLinkResponse> =
        api.createCasualWatchLink(bearer(requireToken()))

    suspend fun revokeCasualWatchLinks(): Response<Unit> = api.revokeCasualWatchLinks(bearer(requireToken()))

    // --- Message pins ------------------------------------------------------------------

    suspend fun createCasualPin(latitude: Double, longitude: Double, message: String): Response<MapMessagePin> =
        api.createCasualPin(bearer(requireToken()), CreateMapPinRequest(latitude, longitude, message))

    suspend fun deleteCasualPin(pinId: String): Response<Unit> = api.deleteCasualPin(pinId, bearer(requireToken()))

    suspend fun getSessionPins(sessionId: String): Response<List<MapMessagePin>> =
        api.getSessionPins(sessionId, bearer(requireToken()))

    suspend fun createSessionPin(
        sessionId: String, latitude: Double, longitude: Double, message: String,
    ): Response<MapMessagePin> =
        api.createSessionPin(sessionId, bearer(requireToken()), CreateMapPinRequest(latitude, longitude, message))

    suspend fun deleteSessionPin(sessionId: String, pinId: String): Response<Unit> =
        api.deleteSessionPin(sessionId, pinId, bearer(requireToken()))

    // --- GPX routes: the same raw-XML calls iOS makes (CasualStore.setRoute, LocationManager.uploadRoute).

    suspend fun setCasualRoute(gpx: ByteArray): Response<Unit> =
        api.setCasualRoute(bearer(requireToken()), gpx.toRequestBody(GPX_MEDIA_TYPE))

    suspend fun deleteCasualRoute(): Response<Unit> = api.deleteCasualRoute(bearer(requireToken()))

    suspend fun getCasualRoute(runId: String): Response<ResponseBody> =
        api.getCasualRoute(runId, bearer(requireToken()))

    suspend fun uploadSessionRoute(sessionId: String, gpx: ByteArray): Response<Unit> =
        api.uploadSessionRoute(sessionId, bearer(requireToken()), gpx.toRequestBody(GPX_MEDIA_TYPE))

    suspend fun deleteSessionRoute(sessionId: String): Response<Unit> =
        api.deleteSessionRoute(sessionId, bearer(requireToken()))

    suspend fun getSessionRoute(inviteCode: String): Response<ResponseBody> = api.getSessionRoute(inviteCode)

    /** [fix] null asks without a position, which gets the server's placeholder. */
    suspend fun getNearbyEvents(fix: Fix? = null): Response<List<NearbyEvent>> =
        api.getNearbyEvents(bearer(requireToken()), fix?.latitude, fix?.longitude, fix?.accuracyMetres)

    suspend fun joinNearbySession(
        sessionId: String,
        fix: Fix,
        displayName: String?,
        entryCode: String? = null,
        entry: RaceEntry? = null,
    ): Response<SessionMembership> =
        api.joinNearbySession(
            sessionId,
            bearer(requireToken()),
            JoinNearbyRequest(
                fix.latitude, fix.longitude, fix.accuracyMetres, displayName, entryCode, entry?.number, entry?.nameToSend),
        )

    suspend fun updateNearby(
        sessionId: String,
        fix: Fix?,
        enabled: Boolean? = null,
        radiusMeters: Int? = null,
    ): Response<NearbyStatus> =
        api.updateNearby(
            sessionId,
            bearer(requireToken()),
            UpdateNearbyRequest(fix?.latitude, fix?.longitude, fix?.accuracyMetres, enabled, radiusMeters),
        )

    suspend fun getEntryCode(sessionId: String): Response<EntryCodeBody> =
        api.getEntryCode(sessionId, bearer(requireToken()))

    suspend fun setEntryCode(sessionId: String, code: String?): Response<EntryCodeBody> =
        api.setEntryCode(sessionId, bearer(requireToken()), EntryCodeBody(code))

    suspend fun endSession(sessionId: String): Response<Unit> = api.endSession(sessionId, bearer(requireToken()))

    suspend fun getCasualSettings(): Response<CasualSettings> = api.getCasualSettings(bearer(requireToken()))

    suspend fun setCasualVisibleToNonCrew(visible: Boolean): Response<CasualSettings> =
        api.updateCasualSettings(bearer(requireToken()), UpdateCasualSettingsRequest(visibleToNonCrew = visible))

    suspend fun setCasualHideStartArea(hide: Boolean): Response<CasualSettings> =
        api.updateCasualSettings(bearer(requireToken()), UpdateCasualSettingsRequest(hideStartArea = hide))

    suspend fun setCasualVisibleToCrew(visible: Boolean): Response<CasualSettings> =
        api.updateCasualSettings(bearer(requireToken()), UpdateCasualSettingsRequest(visibleToCrew = visible))

    suspend fun getProfile(): Response<ProfileResponse> = api.getProfile(bearer(requireToken()))

    suspend fun updateNickname(nickname: String?): Response<ProfileResponse> =
        api.updateProfile(bearer(requireToken()), UpdateProfileRequest(nickname))

    private fun requireToken(): String =
        tokenStore.accessToken ?: error("No access token — caller must be signed in.")

    /** Auth responses carry the token/user payload we've already consumed into [tokenStore]. */
    private fun <T> stripBody(response: Response<T>): Response<Unit> {
        if (response.isSuccessful) return Response.success(Unit)
        val errorBody = response.errorBody()
            ?: "".toResponseBody("text/plain".toMediaType())
        return Response.error(errorBody, response.raw())
    }
}

private val GPX_MEDIA_TYPE = "application/gpx+xml".toMediaType()
