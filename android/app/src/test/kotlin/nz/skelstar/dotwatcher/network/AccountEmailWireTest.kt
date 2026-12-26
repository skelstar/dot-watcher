package nz.skelstar.dotwatcher.network

import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * The server's email fields as the app reads them (.ai/plans/password-reset.md; server/Models/AuthModels.cs). `needsEmail`
 * is left out of the server's JSON when false, and `email` when there is none, so both must have defaults.
 */
class AccountEmailWireTest {
    private val json = Json { ignoreUnknownKeys = true }

    @Test fun `a plain username has no email and needs one`() {
        val user = json.decodeFromString<AuthenticatedUser>(
            """{"userId":"u1","username":"sam","displayName":"SK","features":[],"needsEmail":true}""",
        )
        assertTrue(user.needsEmail)
        assertNull(user.email)
    }

    @Test fun `an email username is on file but not confirmed`() {
        val user = json.decodeFromString<AuthenticatedUser>(
            """{"userId":"u1","username":"sam@example.com","displayName":"SK","needsEmail":true,"email":"sam@example.com"}""",
        )
        assertTrue(user.needsEmail)
        assertEquals("sam@example.com", user.email)
    }

    @Test fun `a confirmed account has neither field, or only the address`() {
        val plain = json.decodeFromString<AuthenticatedUser>("""{"userId":"u1","username":"sam","displayName":"SK"}""")
        assertFalse(plain.needsEmail)
        assertNull(plain.email)

        val confirmed = json.decodeFromString<AuthenticatedUser>(
            """{"userId":"u1","username":"sam","displayName":"SK","email":"sam@example.com"}""",
        )
        assertFalse(confirmed.needsEmail)
        assertEquals("sam@example.com", confirmed.email)
    }

    @Test fun `the add email reply says whether the address was already confirmed`() {
        assertFalse(json.decodeFromString<AddEmailResponse>("""{"email":"sam@example.com","confirmed":false}""").confirmed)
        assertTrue(json.decodeFromString<AddEmailResponse>("""{"email":"sam@example.com","confirmed":true}""").confirmed)
        assertFalse(json.decodeFromString<AddEmailResponse>("""{"email":"sam@example.com"}""").confirmed)
    }

    @Test fun `the requests carry the field names the server reads`() {
        assertEquals(
            """{"email":"sam@example.com"}""",
            Json.encodeToString(AddEmailRequest.serializer(), AddEmailRequest("sam@example.com")),
        )
        assertEquals(
            """{"email":"sam@example.com"}""",
            Json.encodeToString(PasswordResetRequest.serializer(), PasswordResetRequest("sam@example.com")),
        )
    }
}
