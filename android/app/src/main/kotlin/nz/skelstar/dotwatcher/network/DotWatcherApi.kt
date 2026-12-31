package nz.skelstar.dotwatcher.network

import android.annotation.SuppressLint
import android.content.Context
import android.os.Build
import android.provider.Settings
import com.jakewharton.retrofit2.converter.kotlinx.serialization.asConverterFactory
import kotlinx.serialization.Serializable
import kotlinx.serialization.decodeFromString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import nz.skelstar.dotwatcher.BuildConfig
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.RequestBody
import okhttp3.ResponseBody
import okhttp3.logging.HttpLoggingInterceptor
import retrofit2.Response
import retrofit2.Retrofit
import retrofit2.http.Body
import retrofit2.http.DELETE
import retrofit2.http.GET
import retrofit2.http.Header
import retrofit2.http.POST
import retrofit2.http.PUT
import retrofit2.http.Path
import retrofit2.http.Query

/**
 * Every request from the app must carry X-Api-Version, matching iOS and web (see
 * repo root README.md, "Client compatibility"). The server's current floor is 1
 * (server/appsettings.json's MinimumApiVersion) — bump this only when the app adopts
 * a change that could break against an older server.
 */
private const val API_VERSION = "1"

// --- Wire models -------------------------------------------------------------------
// Field names below are load-bearing: they must match the server's camelCase JSON exactly
// (see tests/DotWatcher.Server.Tests/ContractTests.cs), not just the Kotlin naming convention.

@Serializable
data class RegisterRequest(
    val username: String,
    val password: String,
    val displayName: String,
)

@Serializable
data class LoginRequest(
    val username: String,
    val password: String,
)

@Serializable
data class AuthenticatedUser(
    val userId: String,
    val username: String,
    val displayName: String,
    // Server-driven settings, e.g. config.palette (see data/RemotePalette.kt). Kept as raw JSON so an
    // unexpected shape in here can never fail a sign-in; null from a server that does not send it.
    val config: JsonObject? = null,
    // What the account can use (e.g. "map-pins"); null from a server that does not send it.
    val features: List<String>? = null,
    /** Server notifications waiting (GET /me only); null when none. See [nz.skelstar.dotwatcher.location.ServerAlerts]. */
    val alerts: Int? = null,
    /** A guest account, made by joining a race without signing up (.ai/plans/scan-and-run.md). Absent for others. */
    val isGuest: Boolean = false,
    /** A full account without a confirmed email, so it can't reset its password (.ai/plans/password-reset.md). The
     *  server leaves it out when false. */
    val needsEmail: Boolean = false,
    /** The address on file, confirmed or not (so the app can say "Confirm" rather than "Add"); null when none. */
    val email: String? = null,
)

/** `POST /auth/password-reset`: "Forgot your password?". [returnTo] is a page on the web app to come back to; the apps
 *  send none. */
@Serializable
data class PasswordResetRequest(
    val email: String,
    val returnTo: String? = null,
)

/** `POST /me/email`: an address to add to the account; the server emails a link that confirms it. */
@Serializable
data class AddEmailRequest(
    val email: String,
)

/** [confirmed] is true when the address was already confirmed, so nothing was sent. */
@Serializable
data class AddEmailResponse(
    val email: String,
    val confirmed: Boolean = false,
)

/** `POST /auth/guest`: join a race without an account. [requestId] stays the same for retries of one join, so a
 *  second tap after a lost reply finds the same account. [initials] for a race shown by initials; [raceNumber] (and
 *  an optional [name]) for one shown by number. */
@Serializable
data class GuestJoinRequest(
    val inviteCode: String,
    val requestId: String,
    val initials: String? = null,
    val raceNumber: String? = null,
    val name: String? = null,
)

/** `POST /auth/guest`'s reply: the guest account's sign-in and the group it joined. */
@Serializable
data class GuestJoinResponse(
    val accessToken: String,
    val expiresAt: String,
    val user: AuthenticatedUser,
    val session: SessionMembership,
)

@Serializable
data class AuthResponse(
    val accessToken: String,
    val expiresAt: String,
    val user: AuthenticatedUser,
)

@Serializable
data class CreateSessionRequest(
    val sessionName: String? = null,
    val displayName: String? = null,
    val maxLengthHours: Int? = null,
    // Nearby join (see .ai/plans/nearby-join.md): with [nearby] the name is a public title and a position is
    // required, which becomes the first join location. All absent for an ordinary session.
    val nearby: Boolean? = null,
    val nearbyRadiusMeters: Int? = null,
    val latitude: Double? = null,
    val longitude: Double? = null,
    val accuracy: Double? = null,
    /** Groups: the code people need to join (4-8 letters or digits). Nearby sessions only. */
    val entryCode: String? = null,
    /** "Get a notification when someone joins (in app)": the organiser gets a notification for each join. Absent means off. */
    val alertOnJoin: Boolean? = null,
    /** Who sees who ("anon" or "organiser"; see GroupRule). Left out for Everyone, so an older server still accepts it. */
    val visibility: String? = null,
    /** How the group shows people ("number"; see GroupShownBy). Left out for Initials, today's behaviour. */
    val shownBy: String? = null,
    /** "Let people without an account join": the invite code works for a guest too. Absent means off, so an older server still accepts it. */
    val allowGuests: Boolean? = null,
)

/** "Get a notification when someone joins (in app)", as the organiser sees it. Also the body to change it. */
@Serializable
data class AlertOnJoinBody(val enabled: Boolean)

/** "Let people without an account join", as the organiser sees it. Also the body to change it. */
@Serializable
data class AllowGuestsBody(val enabled: Boolean)

/** A notification the server decided this person should get (see .ai/plans/server-notifications.md). */
@Serializable
data class ServerAlert(
    val id: String,
    val kind: String,
    val title: String,
    val body: String,
    /** What a tap opens: "go_map", "group:{sessionId}", "join:{sessionId}", or null for just the app. */
    val tap: String? = null,
)

@Serializable
data class TakeAlertsResponse(val alerts: List<ServerAlert> = emptyList())

/** "app_opened" or "app_backgrounded" (server/Activity/activity-events.json). */
@Serializable
data class AppActivityRequest(val kind: String)

/** "shown" or "tapped". */
@Serializable
data class AlertSeenRequest(val seen: String)

/** A group's entry code, as the organiser sees it; null when it has none. Also the body to change it. */
@Serializable
data class EntryCodeBody(val entryCode: String? = null)

@Serializable
data class JoinSessionRequest(
    val displayName: String? = null,
    val role: String? = null,
    /** In a group shown by number (.ai/plans/scan-and-run.md): the joiner's number and an optional name. */
    val raceNumber: String? = null,
    val name: String? = null,
)

/** A group's public details from its code (`GET /session-invites/{code}`), for the join sheet. Everything after the
 *  name and organiser is newer than some servers; each default matches what an older server meant. */
@Serializable
data class InviteDetails(
    val sessionName: String,
    val ownerDisplayName: String,
    val ended: Boolean = false,
    /** False for a race's watch code, which can only watch (.ai/plans/scan-and-run.md, step 3). */
    val canJoin: Boolean = true,
    /** Whether people can join without an account (a race). */
    val allowGuests: Boolean = false,
    val shownBy: String? = null,
    val visibility: String? = null,
    val endsAt: String? = null,
) {
    /** The details as the join sheet's group, so joining by code uses the same sheet as joining nearby. */
    fun asEvent(code: String): NearbyEvent = NearbyEvent(
        id = "code-$code",
        eyebrow = "Group code $code",
        title = sessionName,
        subtitle = "Organised by $ownerDisplayName",
        organiser = ownerDisplayName,
        endsAt = endsAt,
        visibility = visibility,
        shownBy = shownBy,
    )
}

@Serializable
data class SessionMembership(
    val sessionId: String,
    val sessionName: String,
    val inviteCode: String,
    val role: String,
    val displayName: String,
    val ownerDisplayName: String? = null,
    /** ISO-8601 UTC time the session was created; null from older servers. */
    val createdAt: String? = null,
    /** ISO-8601 UTC time the session (a group) ends; null from older servers. */
    val endsAt: String? = null,
    /** Whether this account organised the session; false from older servers. */
    val isOwner: Boolean = false,
    /** The organiser's view of whether people nearby can find it; null for everyone else and older servers. */
    val nearby: Boolean? = null,
    /** The organiser's nearby radius in metres while it's shown nearby; null for everyone else and older servers. */
    val nearbyRadiusMeters: Int? = null,
    /** The group's rule for who sees whom ("everyone", "anon", "organiser"); null from older servers. Read it as
     *  `rule` (see GroupRule). */
    val visibility: String? = null,
    /** A race's watch code, for family to watch on the web (its invite code then only joins); null for a group
     *  watched by its invite code, and from older servers. See .ai/plans/scan-and-run.md, step 3. */
    val watchCode: String? = null,
    /** How the group shows people ("initials" or "number"); null from older servers. See GroupShownBy. */
    val shownBy: String? = null,
    /** The caller's number in a group shown by number; null otherwise and from older servers. */
    val raceNumber: String? = null,
)

/** Someone who has joined a session, whether or not they are sending positions. Blocking needs the id. */
@Serializable
data class SessionRunner(val userId: String, val displayName: String)

/** Someone the caller has blocked, account-wide. [blockedAt] is an ISO-8601 UTC time. */
@Serializable
data class BlockedUser(val userId: String, val displayName: String, val blockedAt: String)

// --- Crew (server: Controllers/CrewController.cs) -----------------------------------
// A crew is mutual and tied to the account. Members are added only by redeeming a one-time code the
// other person sent. The server never returns usernames here: people are shown by nickname, falling
// back to their account initials (displayName).

@Serializable
data class CrewMember(
    val userId: String,
    val nickname: String? = null,
    val displayName: String,
    /** ISO-8601 UTC time the two became crew. */
    val since: String,
)

@Serializable
data class CrewOverview(val crew: List<CrewMember> = emptyList())

/** A one-time code for the caller to send to one person; usable once, for 24 hours. */
@Serializable
data class CrewCode(val code: String, val expiresAt: String)

/** Whose code this is, for the confirm screen. Previewing adds no one. */
@Serializable
data class CrewCodePreview(
    val userId: String,
    val nickname: String? = null,
    val displayName: String,
    val alreadyCrew: Boolean = false,
)

// "Find new crew" (server: CrewController /me/crew/finding). Adding crew in person: both people turn it on,
// see each other within 50 m by name only, and become crew once both have accepted. Two minutes at most.

/** A position for "Find new crew"; accuracy in metres, 100 or better. */
@Serializable
data class CrewFindingRequest(val latitude: Double, val longitude: Double, val accuracy: Double? = null)

/** Someone nearby who also has it on. [id] is a token for their current window, not an account id. */
@Serializable
data class CrewNearbyPerson(
    val id: String,
    val nickname: String? = null,
    val displayName: String,
    /** This person tapped them and accepted. */
    val youAccepted: Boolean = false,
    /** They tapped this person and accepted; accepting back makes the two crew. */
    val acceptedYou: Boolean = false,
)

@Serializable
data class CrewFindingState(
    /** ISO-8601 UTC time the window closes by itself. */
    val expiresAt: String,
    val people: List<CrewNearbyPerson> = emptyList(),
    /** People who became crew during this window. */
    val added: List<CrewMember> = emptyList(),
)

@Serializable
data class ProfileResponse(val nickname: String? = null)

/** A null (or blank) nickname clears it. */
@Serializable
data class UpdateProfileRequest(val nickname: String?)

// --- Casual tracking (server: Controllers/CasualController.cs) ------------------------
// Start tracking without creating or joining a session. See .ai/plans/casual-tracking.md.

@Serializable
data class CasualStartResponse(val sessionId: String, val runId: String)

/** Whether people outside the caller's crew can see them, as an anonymous dot. Off by default. */
@Serializable
data class CasualSettings(
    val visibleToNonCrew: Boolean = false,
    /** People who aren't in the crew don't see the caller until 300 m from where the run began. On by default. */
    val hideStartArea: Boolean = true,
    /** Whether the caller's crew see them. On by default; absent from older servers, which always show crew. */
    val visibleToCrew: Boolean = true,
)

/** Fields left null are left alone by the server. */
@Serializable
data class UpdateCasualSettingsRequest(
    val visibleToNonCrew: Boolean? = null,
    val hideStartArea: Boolean? = null,
    val visibleToCrew: Boolean? = null,
)

// --- Events near you (server: Controllers/EventsController.cs) --------------------------

/** A public event shown on the start screen. [eyebrow] is the small line above the title. [sessionId] is set
 *  when this is a session the person can join from where they are; null for the placeholder. [organiser] is the
 *  organiser's display name, drawn as a small dot in front of the event's name; null from servers that don't send it, and
 *  on the placeholder, when the sign shows [subtitle] as text. */
@Serializable
data class NearbyEvent(
    val id: String,
    val eyebrow: String,
    val title: String,
    val subtitle: String,
    val sessionId: String? = null,
    val organiser: String? = null,
    /** True when joining needs the organiser's entry code; null from older servers. */
    val needsCode: Boolean? = null,
    /** ISO-8601 UTC time the group ends; null from older servers. */
    val endsAt: String? = null,
    /** The group's rule for who sees whom; null from older servers. Read it as `rule` (see GroupRule). */
    val visibility: String? = null,
    /** How the group shows people ("initials" or "number"); null from older servers. See GroupShownBy. */
    val shownBy: String? = null,
)

// --- Nearby join (server: Controllers/SessionsController.cs) ---------------------------

/** Joining a session from the nearby list; the server checks the position against the session's radius. */
@Serializable
data class JoinNearbyRequest(
    val latitude: Double,
    val longitude: Double,
    val accuracy: Double? = null,
    val displayName: String? = null,
    /** The organiser's entry code, when the tile said one is needed. Case and spaces don't matter. */
    val entryCode: String? = null,
    /** In a group shown by number: the joiner's number and an optional name. */
    val raceNumber: String? = null,
    val name: String? = null,
)

/** The organiser's Ping: a fresh fix sets the join location; [enabled] and [radiusMeters] change the setting.
 *  Switching off needs no fix. */
@Serializable
data class UpdateNearbyRequest(
    val latitude: Double? = null,
    val longitude: Double? = null,
    val accuracy: Double? = null,
    val enabled: Boolean? = null,
    val radiusMeters: Int? = null,
)

/** A session's nearby setting as the server reports it. No coordinates: they never leave the server. */
@Serializable
data class NearbyStatus(val nearby: Boolean, val radiusMeters: Int)

/** Yourself or someone in your crew, out casually. The same fields as [RunnerPosition] plus
 *  [inSession] (they are in a named session rather than out casually: the lock) and [isSelf]. */
@Serializable
data class CasualPosition(
    val runnerName: String,
    val latitude: Double,
    val longitude: Double,
    val heading: Double? = null,
    val timestamp: String,
    val isUltraConstrained: Boolean = false,
    val inSession: Boolean = false,
    val isSelf: Boolean = false,
    /** The account's display name (its initials), for the letters on the dot. [runnerName] can be a crew
     *  nickname, which would be cut down to its first two letters. Absent from older servers. */
    val displayName: String? = null,
    /** Shown because they share a group with you, not because they're crew: drawn faint. Absent (false)
     *  from older servers and for crew. */
    val inGroup: Boolean = false,
    /** The account behind a crew or group dot, so it can be blocked or reported. Absent for your own dot and
     *  from older servers. */
    val userId: String? = null,
    /** Shown because of a group shown by number (.ai/plans/scan-and-run.md): drawn as a small dot with this number on
     *  a tag. Absent for crew (who see initials), initials groups, and from older servers. */
    val raceNumber: String? = null,
    /** When their phone expects to send next (see `ageAllowance`). Null from older clients. */
    val nextExpectedAt: String? = null,
)

/** Someone who is not in your crew: a position and nothing else, so there is no name or id to show. */
@Serializable
data class NearbyDot(
    val latitude: Double,
    val longitude: Double,
    val heading: Double? = null,
    val inSession: Boolean = false,
)

/** A secret link that lets someone with no account or app watch the caller's current run on the web.
 *  [path] is relative to the web site (`/watch/{token}`); the full link is the web base URL plus it. */
@Serializable
data class CasualWatchLinkResponse(val token: String, val path: String)

/** A GPX route on the run of someone the caller can see (themselves, or crew who are out). Only a
 *  reference: the file is fetched from GET /casual/runs/{runId}/route, again only when [uploadedAt]
 *  changes. [runnerName] matches that person's entry in [CasualLiveResponse.positions]. */
@Serializable
data class CasualRouteRef(val runnerName: String, val runId: String, val uploadedAt: String)

@Serializable
data class CasualLiveResponse(
    val participants: List<String> = emptyList(),
    val positions: List<List<CasualPosition>> = emptyList(),
    val nearby: List<NearbyDot> = emptyList(),
    /** Null or missing on a server from before routes. */
    val routes: List<CasualRouteRef>? = null,
    /** Join areas of coded groups near the caller. Only sent while the caller is out;
     *  null or missing otherwise, and on an older server. */
    val groupAreas: List<GroupArea>? = null,
    /** Server notifications waiting; null when none. */
    val alerts: Int? = null,
    /** Message pins on this person's run and their crew's; null or missing on a server from before pins. */
    val pins: List<MapMessagePin>? = null,
    /** How many more pins this person can drop; null on an older server. */
    val pinsLeft: Int? = null,
    /** The group a pin dropped now would belong to; null outside any group. */
    val pinGroup: String? = null,
)

/** A message pin as this viewer sees it: [isMine] and [canDelete] are worked out by the server. */
@Serializable
data class MapMessagePin(
    val id: String,
    /** The name this viewer knows the author by. */
    val author: String,
    val latitude: Double,
    val longitude: Double,
    val message: String,
    val createdAt: String,
    val isMine: Boolean = false,
    val canDelete: Boolean = false,
    /** Dropped by the group's organiser; false on an older server. */
    val isOrganiser: Boolean = false,
    /** The author's number, when their group shows people by number; null otherwise and from an older server. */
    val raceNumber: String? = null,
)

@Serializable
data class CreateMapPinRequest(val latitude: Double, val longitude: Double, val message: String)

/** A group near the caller that asks for an entry code: its join area, drawn as a yellow spot on the
 *  Go map. Groups without a code keep their meeting point secret, so the server never sends those. */
@Serializable
data class GroupArea(
    val sessionId: String,
    val name: String,
    val latitude: Double,
    val longitude: Double,
    val radiusMeters: Int,
)

@Serializable
data class LocationUpdate(
    val runnerName: String? = null,
    val sessionId: String,
    val latitude: Double,
    val longitude: Double,
    val heading: Double? = null,
    val timestamp: String,
    /** 0-100 battery percentage at capture time; null when unknown. Server persists it. */
    val batteryLevel: Int? = null,
    /** When the next position is due (see `nextExpectedAt()`); null when none is known to be coming. */
    val nextExpectedAt: String? = null,
)

@Serializable
data class RunnerPosition(
    val runnerName: String,
    val latitude: Double,
    val longitude: Double,
    val heading: Double? = null,
    val timestamp: String,
    /** Self-reported by the runner's device; drives the satellite badge on their marker. Absent
     *  from older servers/clients, hence the default. */
    val isUltraConstrained: Boolean = false,
    /** The account's display name, for the letters on the dot when [runnerName] is a crew nickname.
     *  Only the casual map sets it; null means draw the letters from [runnerName]. */
    val displayName: String? = null,
    /** Only in a Go post's reply (a `CasualLiveResponse`): in a named session rather than on a Go run,
     *  and this account's own position. False in a session reply. Read by crew-out alerts. */
    val inSession: Boolean = false,
    val isSelf: Boolean = false,
    /** Only in a Go post's reply: shown because they share a group with you, not as crew. No crew alert. */
    val inGroup: Boolean = false,
    /** In a group shown by number (.ai/plans/scan-and-run.md): drawn as a small dot with this number on a tag. */
    val raceNumber: String? = null,
    /** When their phone expects to send next (see `ageAllowance`). Null from older clients. */
    val nextExpectedAt: String? = null,
)

/** A crash saved by [nz.skelstar.dotwatcher.crash.CrashReporter] and uploaded on the next launch.
 *  Matches the server's `ClientErrorReport`. */
@Serializable
data class ClientErrorReport(
    val stackTrace: String,
    val threadName: String? = null,
    val occurredAt: String? = null,
    val occurrences: Int? = null,
    val appVersion: String? = null,
    val osVersion: String? = null,
    val deviceModel: String? = null,
)

@Serializable
data class LocationPostResponse(
    val participants: List<String> = emptyList(),
    val positions: List<List<RunnerPosition>> = emptyList(),
    /** Server notifications waiting (Go posts only); null when none. */
    val alerts: Int? = null,
)

/** Shape of every error response body across the API — a bare `{ "error": "..." }`, per every
 *  BadRequest/Conflict/etc. call in the server's controllers (server/Controllers). Not a
 *  server-declared contract type (those controllers return anonymous objects), just this
 *  client's model of the convention. */
@Serializable
data class ApiErrorResponse(
    val error: String? = null,
    /** Only on the 409 for "you already have an active session": that session's id. */
    val sessionId: String? = null,
    /** Why a request was refused, where the server says: "entry_code" on a nearby join with a missing or
     *  wrong entry code. */
    val reason: String? = null,
)

/** [ApiErrorResponse.reason] on a nearby join refused for a missing or wrong entry code. */
const val ENTRY_CODE_REASON = "entry_code"

/**
 * The failed response's body as [ApiErrorResponse], or null if it isn't that shape (e.g. a proxy's HTML
 * error page, or a genuinely empty body). A response body can be read once, so a caller that needs more
 * than the message reads it here and keeps the result.
 */
fun Response<*>.parsedError(): ApiErrorResponse? =
    errorBody()?.string()?.let {
        runCatching { Json { ignoreUnknownKeys = true }.decodeFromString<ApiErrorResponse>(it) }.getOrNull()
    }

/**
 * Best-effort extraction of the server's own error message from a failed response, falling back
 * to the HTTP status code alone if the body isn't the expected shape — better UX than always
 * showing a bare status code, without assuming the body is well-formed.
 */
fun Response<*>.errorMessageOrStatus(): String = parsedError()?.error ?: "Request failed (${code()})."

// Paths below are deliberately relative (no leading "/"): Retrofit resolves them against
// baseUrl with normal URL-relative semantics, and a leading "/" would resolve against the
// server root, silently dropping any path prefix in baseUrl (production's is ".../api" — see
// app/build.gradle.kts's API_BASE_URL). See DotWatcherApiClient.create for the matching
// trailing-"/" requirement on baseUrl itself.
interface DotWatcherApi {
    @POST("auth/register")
    suspend fun register(
        @Body request: RegisterRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AuthResponse>

    @POST("auth/login")
    suspend fun login(
        @Body request: LoginRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AuthResponse>

    /** Joins a race without an account: the server makes a guest account and joins in one step. */
    @POST("auth/guest")
    suspend fun joinAsGuest(
        @Body request: GuestJoinRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<GuestJoinResponse>

    /** Unauthenticated: a crash can happen before anyone has signed in. */
    @POST("client-errors")
    suspend fun postClientError(
        @Body report: ClientErrorReport,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** A guest makes a full account (.ai/plans/scan-and-run.md, step 6): the same account, with an email, a password and
     *  initials. */
    @POST("me/account")
    suspend fun makeAccount(
        @Header("Authorization") bearerToken: String,
        @Body request: RegisterRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AuthResponse>

    /** "Forgot your password?" (.ai/plans/password-reset.md): the server emails a reset link to a confirmed address and
     *  always answers 202 with no body, whether or not an account has it. */
    @POST("auth/password-reset")
    suspend fun requestPasswordReset(
        @Body request: PasswordResetRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Adds an email address to the caller's account and has the server send the link that confirms it. */
    @POST("me/email")
    suspend fun addEmail(
        @Header("Authorization") bearerToken: String,
        @Body request: AddEmailRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AddEmailResponse>

    /** The caller's account, including the server's `config` (the palette). */
    @GET("me")
    suspend fun getMe(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AuthenticatedUser>

    /** The app came to the front or went to the background, for the admin Activity tab. */
    @POST("me/activity")
    suspend fun reportAppActivity(
        @Header("Authorization") bearerToken: String,
        @Body request: AppActivityRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @POST("auth/logout")
    suspend fun logout(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @POST("sessions")
    suspend fun createSession(
        @Header("Authorization") bearerToken: String,
        @Body request: CreateSessionRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<SessionMembership>

    @POST("session-invites/{inviteCode}/join")
    suspend fun joinSession(
        @Path("inviteCode") inviteCode: String,
        @Header("Authorization") bearerToken: String,
        @Body request: JoinSessionRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<SessionMembership>

    @GET("me/sessions")
    suspend fun getMySessions(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<SessionMembership>>

    /** Permanently deletes the caller's account and the sessions they own — matches iOS's
     *  delete-account action in AuthSheet.swift. */
    @DELETE("me")
    suspend fun deleteAccount(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Removes the caller's own membership from a session — matches iOS's
     *  LocationManager.swift `leaveSession(sessionId:)`. */
    @DELETE("me/sessions/{sessionId}/membership")
    suspend fun leaveSession(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @POST("location")
    suspend fun postLocation(
        @Header("Authorization") bearerToken: String,
        @Body update: LocationUpdate,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<LocationPostResponse>

    @GET("locations/{sessionId}")
    suspend fun getLatestPositions(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<List<RunnerPosition>>>

    /** Everyone who has joined the session (not just those sending positions), with their user ids. */
    @GET("sessions/{sessionId}/runners")
    suspend fun getSessionRunners(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<SessionRunner>>

    @GET("me/blocks")
    suspend fun getBlockedUsers(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<BlockedUser>>

    /** Ends any session membership shared with the user and stops them joining the caller's sessions. */
    @POST("me/blocks/{userId}")
    suspend fun blockUser(
        @Path("userId") userId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @DELETE("me/blocks/{userId}")
    suspend fun unblockUser(
        @Path("userId") userId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @GET("me/crew")
    suspend fun getCrew(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewOverview>

    @DELETE("me/crew/{userId}")
    suspend fun removeCrewMember(
        @Path("userId") userId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @POST("me/crew/codes")
    suspend fun createCrewCode(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewCode>

    @GET("me/crew/codes")
    suspend fun getCrewCodes(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<CrewCode>>

    @DELETE("me/crew/codes/{code}")
    suspend fun revokeCrewCode(
        @Path("code") code: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @GET("me/crew/codes/{code}")
    suspend fun previewCrewCode(
        @Path("code") code: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewCodePreview>

    @POST("me/crew/codes/{code}/redeem")
    suspend fun redeemCrewCode(
        @Path("code") code: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewMember>

    @POST("me/crew/finding")
    suspend fun startCrewFinding(
        @Body request: CrewFindingRequest,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewFindingState>

    @PUT("me/crew/finding")
    suspend fun refreshCrewFinding(
        @Body request: CrewFindingRequest,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewFindingState>

    @DELETE("me/crew/finding")
    suspend fun stopCrewFinding(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @POST("me/crew/finding/{id}/accept")
    suspend fun acceptCrewFinding(
        @Path("id") id: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CrewFindingState>

    @POST("casual/start")
    suspend fun casualStart(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CasualStartResponse>

    @POST("casual/stop")
    suspend fun casualStop(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** 409 when the caller isn't out on a run; 404 on a server (or account) without casual. */
    @POST("casual/watch-link")
    suspend fun createCasualWatchLink(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CasualWatchLinkResponse>

    @DELETE("casual/watch-link")
    suspend fun revokeCasualWatchLinks(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    @GET("casual/live")
    suspend fun casualLive(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CasualLiveResponse>

    /** Drops a pin on the caller's current run. 409 when they aren't out or the run has the most pins allowed;
     *  403 without the "map-pins" feature. */
    @POST("casual/pins")
    suspend fun createCasualPin(
        @Header("Authorization") bearerToken: String,
        @Body request: CreateMapPinRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<MapMessagePin>

    @DELETE("casual/pins/{pinId}")
    suspend fun deleteCasualPin(
        @Path("pinId") pinId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** The session's message pins. They don't come with position reads, so the map polls this. */
    @GET("sessions/{sessionId}/pins")
    suspend fun getSessionPins(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<MapMessagePin>>

    @POST("sessions/{sessionId}/pins")
    suspend fun createSessionPin(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: CreateMapPinRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<MapMessagePin>

    @DELETE("sessions/{sessionId}/pins/{pinId}")
    suspend fun deleteSessionPin(
        @Path("sessionId") sessionId: String,
        @Path("pinId") pinId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Sets the GPX route (raw XML) on the caller's current run, replacing any. 409 when they aren't
     *  out; 400 for a file the server can't read as a route. */
    @POST("casual/route")
    suspend fun setCasualRoute(
        @Header("Authorization") bearerToken: String,
        @Body gpx: RequestBody,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Takes the route off the caller's current run. Safe to repeat. */
    @DELETE("casual/route")
    suspend fun deleteCasualRoute(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** The GPX for a run listed in [CasualLiveResponse.routes]. 404 unless the caller can see that
     *  person right now and the run has a route. */
    @GET("casual/runs/{runId}/route")
    suspend fun getCasualRoute(
        @Path("runId") runId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<ResponseBody>

    /** Replaces the session's GPX route (raw XML). Any member; 403 for anyone else. */
    @POST("sessions/{sessionId}/route")
    suspend fun uploadSessionRoute(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body gpx: RequestBody,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Deletes the session's GPX route. 404 when it has none. */
    @DELETE("sessions/{sessionId}/route")
    suspend fun deleteSessionRoute(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** A group's public details by its code; no auth. 404 when no group has that code. */
    @GET("session-invites/{inviteCode}")
    suspend fun getInviteDetails(
        @Path("inviteCode") inviteCode: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<InviteDetails>

    /** The session's GPX route by invite code; no auth. 404 when the session has none. */
    @GET("session-invites/{inviteCode}/route")
    suspend fun getSessionRoute(
        @Path("inviteCode") inviteCode: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<ResponseBody>

    /** 404 on a server without events. With [lat] and [lon] the server lists the runs the person can
     *  join from there; without them it sends its placeholder. 429 after too many lookups. */
    @GET("me/events/nearby")
    suspend fun getNearbyEvents(
        @Header("Authorization") bearerToken: String,
        @Query("lat") lat: Double? = null,
        @Query("lon") lon: Double? = null,
        @Query("accuracy") accuracy: Double? = null,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<List<NearbyEvent>>

    /** Joins a session from the nearby list as a runner. Every refusal is the same 404. */
    @POST("nearby/sessions/{sessionId}/join")
    suspend fun joinNearbySession(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: JoinNearbyRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<SessionMembership>

    /** Takes the server notifications waiting for the caller; each is handed out once. */
    @POST("me/alerts/take")
    suspend fun takeAlerts(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<TakeAlertsResponse>

    /** Reports a notification shown or tapped. 404 unless it is the caller's. */
    @POST("me/alerts/{id}/seen")
    suspend fun alertSeen(
        @Path("id") id: String,
        @Header("Authorization") bearerToken: String,
        @Body request: AlertSeenRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** Owner only: "Get a notification when someone joins (in app)" for the group. */
    @GET("sessions/{sessionId}/alert-on-join")
    suspend fun getAlertOnJoin(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AlertOnJoinBody>

    /** Owner only: turn "Get a notification when someone joins (in app)" on or off. */
    @PUT("sessions/{sessionId}/alert-on-join")
    suspend fun setAlertOnJoin(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: AlertOnJoinBody,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AlertOnJoinBody>

    /** Owner only: "Let people without an account join" for the group. 403 for a group shown by number, or one that isn't theirs. */
    @GET("sessions/{sessionId}/allow-guests")
    suspend fun getAllowGuests(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AllowGuestsBody>

    /** Owner only: let people without an account join the group with its invite code, or stop it. */
    @PUT("sessions/{sessionId}/allow-guests")
    suspend fun setAllowGuests(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: AllowGuestsBody,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<AllowGuestsBody>

    /** Owner only: the group's entry code (null when none). */
    @GET("sessions/{sessionId}/entry-code")
    suspend fun getEntryCode(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<EntryCodeBody>

    /** Owner only: set, change or (null) clear the group's entry code. People already in stay in. */
    @PUT("sessions/{sessionId}/entry-code")
    suspend fun setEntryCode(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: EntryCodeBody,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<EntryCodeBody>

    /** Owner only: set the join location and/or change the nearby switch and range. */
    @PUT("sessions/{sessionId}/nearby")
    suspend fun updateNearby(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Body request: UpdateNearbyRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<NearbyStatus>

    /** Owner only: ends the session for everyone. */
    @POST("sessions/{sessionId}/end")
    suspend fun endSession(
        @Path("sessionId") sessionId: String,
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<Unit>

    /** 404 on a server without casual, or for an account that hasn't been given it. */
    @GET("me/casual/settings")
    suspend fun getCasualSettings(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CasualSettings>

    @PUT("me/casual/settings")
    suspend fun updateCasualSettings(
        @Header("Authorization") bearerToken: String,
        @Body request: UpdateCasualSettingsRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<CasualSettings>

    @GET("me/profile")
    suspend fun getProfile(
        @Header("Authorization") bearerToken: String,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<ProfileResponse>

    @PUT("me/profile")
    suspend fun updateProfile(
        @Header("Authorization") bearerToken: String,
        @Body request: UpdateProfileRequest,
        @Header("X-Api-Version") apiVersion: String = API_VERSION,
    ): Response<ProfileResponse>
}

/** Flags [UpdateRequiredState] on any `426 Upgrade Required` response, regardless of which
 *  endpoint triggered it — an application interceptor sees every request/response, mirroring
 *  iOS's single check inside its shared low-level request-sending function. */
private class UpdateRequiredInterceptor : okhttp3.Interceptor {
    override fun intercept(chain: okhttp3.Interceptor.Chain): okhttp3.Response {
        val response = chain.proceed(chain.request())
        if (response.code == 426) UpdateRequiredState.markUpdateRequired()
        return response
    }
}

/** Adds the device-identification headers iOS sends on every request (`X-Device-Name`,
 *  `X-Device-Id`, `X-Client-Id`), which the server's request log turns into `DeviceName` /
 *  `DeviceId` / `ClientId` so Android traffic is as traceable as iOS's. */
private class DeviceHeadersInterceptor(context: Context) : okhttp3.Interceptor {
    private val deviceName: String = run {
        val resolver = context.contentResolver
        // The user-set device name (like an iPhone's name); falls back to the hardware model.
        runCatching { Settings.Global.getString(resolver, Settings.Global.DEVICE_NAME) }.getOrNull()
            ?.takeIf { it.isNotBlank() }
            ?: Build.MODEL
    }

    // Stable per device + app signing key and, like iOS's Keychain id, survives reinstall.
    @SuppressLint("HardwareIds")
    private val deviceId: String = runCatching {
        Settings.Secure.getString(context.contentResolver, Settings.Secure.ANDROID_ID)
    }.getOrNull().orEmpty()

    override fun intercept(chain: okhttp3.Interceptor.Chain): okhttp3.Response {
        val request = chain.request().newBuilder()
            .header("X-Device-Name", asciiHeaderValue(deviceName))
            .header("X-Client-Id", "android")
            .header("X-OS-Version", "Android ${Build.VERSION.RELEASE} (API ${Build.VERSION.SDK_INT})")
            .header("X-App-Version", "${BuildConfig.VERSION_NAME} (${BuildConfig.VERSION_CODE})")
            .apply { if (deviceId.isNotEmpty()) header("X-Device-Id", deviceId) }
            .build()
        return chain.proceed(request)
    }
}

/** HTTP header values must be plain ASCII: OkHttp throws on anything else, and a phone named
 *  "Sarah’s Galaxy" (curly apostrophe) would otherwise fail every request. Replaces what can't be
 *  sent with "?" and drops control characters. */
private fun asciiHeaderValue(value: String): String =
    value.map { if (it in ' '..'~') it else '?' }.joinToString("").trim()

object DotWatcherApiClient {
    fun create(baseUrl: String, context: Context): DotWatcherApi {
        val logging = HttpLoggingInterceptor().apply {
            level = HttpLoggingInterceptor.Level.BASIC
        }
        val okHttpClient = OkHttpClient.Builder()
            .addInterceptor(DeviceHeadersInterceptor(context.applicationContext))
            .addInterceptor(UpdateRequiredInterceptor())
            .addInterceptor(logging)
            .build()

        val json = Json { ignoreUnknownKeys = true }

        // Retrofit requires a trailing "/" on baseUrl to resolve relative @GET/@POST paths
        // correctly (see interface note above) — normalize here so callers can pass either form.
        val normalizedBaseUrl = if (baseUrl.endsWith("/")) baseUrl else "$baseUrl/"

        val retrofit = Retrofit.Builder()
            .baseUrl(normalizedBaseUrl)
            .client(okHttpClient)
            .addConverterFactory(json.asConverterFactory("application/json".toMediaType()))
            .build()

        return retrofit.create(DotWatcherApi::class.java)
    }
}

/** Formats a bearer token the way every `Authorization` header on protected calls expects it. */
fun bearer(token: String): String = "Bearer $token"
