package digital.techdaddy.cuebot.core.portal

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import okhttp3.HttpUrl.Companion.toHttpUrl
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class PortalFlowTest {
    private val relay = "fyrsbvvtain3yaljh3d4eu5ka25jvkjt"
    private val key = "LiMg1rMCG7wBaT7HwlOqBrqaqTOGyoa7JxAEw-mJEuc"
    private val secret = "x".repeat(43)

    @Test fun `invite links name the relay next to the portal`() {
        val t = PortalTarget.parse("https://portal.techdaddydigital.com/#i=$secret&r=$relay&k=$key")!!
        assertEquals(PortalTarget(relay, key, "wss://relay.techdaddydigital.com", secret), t)
        assertEquals("wss://cuebot-portal.example.workers.dev", PortalTarget.parse("https://cuebot-portal.example.workers.dev/#r=$relay&k=$key")!!.relayOrigin)
        assertNull(PortalTarget.parse("https://portal.techdaddydigital.com/#r=$relay&k=$key")!!.invite)
    }

    @Test fun `anything else is not an invite`() {
        assertNull(PortalTarget.parse("http://portal.techdaddydigital.com/#i=$secret&r=$relay&k=$key"))
        assertNull(PortalTarget.parse("https://portal.techdaddydigital.com/?r=$relay&k=$key"))
        assertNull(PortalTarget.parse("https://portal.techdaddydigital.com/#r=${relay.uppercase()}&k=$key"))
        assertNull(PortalTarget.parse("https://portal.techdaddydigital.com/#i=short&r=$relay&k=$key"))
        assertNull(PortalTarget.parse("cuebot://pair?v=1"))
        assertNull(PortalTarget.parse("not a link"))
    }

    private val google = PortalProvider("google", "Google", "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&client_id=c", pkce = true)

    @Test fun `providers come from Cuebot's answer and only known hosts are opened`() {
        val answer = Json.parseToJsonElement("""{"ok":true,"providers":[{"id":"google","name":"Google","authorize":"${google.authorize}","pkce":true},
            {"id":"twitch","name":"Twitch","authorize":"https://id.twitch.tv/oauth2/authorize?client_id=t","pkce":false},{"name":"broken"}]}""").jsonObject
        assertEquals(listOf("google", "twitch"), PortalProvider.list(answer).map { it.id })

        val pending = PortalSignIn.start(PortalTarget(relay, key, "wss://relay.example", secret), google)
        assertTrue(pending.state.startsWith("app."))
        val url = PortalSignIn.authorizeUrl(google, pending).toHttpUrl()
        assertEquals(pending.state, url.queryParameter("state"))
        assertEquals(PortalSignIn.challenge(pending.verifier), url.queryParameter("code_challenge"))
        assertEquals("S256", url.queryParameter("code_challenge_method"))
        val twitch = PortalSignIn.authorizeUrl(PortalProvider.list(answer)[1], pending).toHttpUrl()
        assertNull(twitch.queryParameter("code_challenge"))
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(google.copy(authorize = "https://evil.example/auth"), pending) }
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(google.copy(authorize = "http://accounts.google.com/auth"), pending) }
        // RFC 7636, appendix B.
        assertEquals("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", PortalSignIn.challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"))
    }

    @Test fun `a relay on the invite's own host may serve its own sign-in page, a portal domain's relay may not`() {
        val demo = google.copy(authorize = "https://cuebot-test.example.net/demo-signin?client_id=demo")
        val own = PortalSignIn.start(PortalTarget.parse("https://cuebot-test.example.net/#i=$secret&r=$relay&k=$key")!!, demo)
        assertEquals("cuebot-test.example.net", PortalSignIn.authorizeUrl(demo, own).toHttpUrl().host)
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(demo.copy(authorize = "https://other.example.net/demo-signin"), own) }
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(demo.copy(authorize = "https://cuebot-test.example.net:8443/demo-signin"), own) }
        val real = PortalSignIn.start(PortalTarget.parse("https://portal.example.net/#i=$secret&r=$relay&k=$key")!!, demo)
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(demo.copy(authorize = "https://relay.example.net/demo-signin"), real) }
        assertThrows(IllegalArgumentException::class.java) { PortalSignIn.authorizeUrl(demo.copy(authorize = "https://portal.example.net/demo-signin"), real) }
    }

    @Test fun `an ID-token sign-in carries a nonce bound to this Cuebot, invite and verifier`() {
        val answer = Json.parseToJsonElement("""{"providers":[
            {"id":"google","authorize":"${google.authorize}&nonce=stolen&nonce=again&response_mode=form_post","pkce":false,"flow":"id_token","nonce":"n-1"},
            {"id":"twitch","authorize":"https://id.twitch.tv/oauth2/authorize?client_id=t","nonce":"n-2"},
            {"id":"discord","authorize":"https://discord.com/oauth2/authorize?client_id=d","flow":"id_token"}]}""").jsonObject
        val (g, twitch, discord) = PortalProvider.list(answer)
        assertEquals(listOf("n-1", null, null), listOf(g.nonce, twitch.nonce, discord.nonce))
        assertEquals("""{"flows":["id_token"]}""", PortalSignIn.FLOWS.toString())

        // Also in PortalIdTokenTests.cs, services/portal/test/flow.test.ts and PortalFlowTests.swift.
        val fixed = PendingSignIn(PortalTarget(relay, "K".repeat(43), "wss://relay.example", "i".repeat(43)), "google", "app.abc", "v".repeat(64), "n-1")
        assertEquals("8FiWqPvRtjp6Oui-QxweMQElGDk-JRYPO_7sZwvYlek", PortalSignIn.signInNonce(fixed))

        val pending = PortalSignIn.start(PortalTarget(relay, key, "wss://relay.example", secret), g)
        val url = PortalSignIn.authorizeUrl(g, pending).toHttpUrl()
        assertEquals(listOf(PortalSignIn.signInNonce(pending)), url.queryParameterValues("nonce"))
        assertEquals(listOf("id_token"), url.queryParameterValues("response_type"))
        assertNull(url.queryParameter("response_mode"))
        assertNull(url.queryParameter("code_challenge"))

        // A code sign-in never carries a nonce someone else picked, nor asks for a token.
        val code = google.copy(authorize = "https://accounts.google.com/o/oauth2/v2/auth?response_type=id_token&nonce=stolen&response_mode=fragment")
        val codeUrl = PortalSignIn.authorizeUrl(code, PortalSignIn.start(pending.target, code)).toHttpUrl()
        assertNull(codeUrl.queryParameter("nonce"))
        assertNull(codeUrl.queryParameter("response_mode"))
        assertEquals("code", codeUrl.queryParameter("response_type"))
    }

    @Test fun `a sign-in takes only the kind of answer it asked for`() {
        val code = PendingSignIn(PortalTarget(relay, key, "wss://relay.example"), "google", "app.abc", "v")
        val token = code.copy(nonce = "n-1")
        assertEquals(PortalSignIn.Return.IdToken("a.b.c"), PortalSignIn.readReturn("cuebot-portal://signin?id_token=a.b.c&state=app.abc", token))
        assertTrue(PortalSignIn.readReturn("cuebot-portal://signin?code=c&state=app.abc", token) is PortalSignIn.Return.Failed)
        assertTrue(PortalSignIn.readReturn("cuebot-portal://signin?id_token=a.b.c&state=app.abc", code) is PortalSignIn.Return.Failed)
        assertTrue(PortalSignIn.readReturn("cuebot-portal://signin?id_token=a.b.c&state=app.other", token) is PortalSignIn.Return.Failed)
    }

    @Test fun `the return hand-over is checked against the sign-in this app started`() {
        val pending = PendingSignIn(PortalTarget(relay, key, "wss://relay.example"), "google", "app.abc", "v")
        assertEquals(PortalSignIn.Return.Code("4/0Ab_x"), PortalSignIn.readReturn("cuebot-portal://signin?code=4%2F0Ab_x&state=app.abc", pending))
        assertEquals(PortalSignIn.Return.Failed("This sign-in did not come from this app. Start again."),
            PortalSignIn.readReturn("cuebot-portal://signin?code=c&state=app.other", pending))
        assertEquals(PortalSignIn.Return.Failed("The sign-in was cancelled."), PortalSignIn.readReturn("cuebot-portal://signin?error=access_denied&state=app.abc", pending))
        assertTrue(PortalSignIn.readReturn("cuebot-portal://signin?code=c&state=app.abc", null) is PortalSignIn.Return.Failed)
        assertTrue(PortalSignIn.readReturn("cuebot://pair?code=c&state=app.abc", pending) is PortalSignIn.Return.Failed)
        assertTrue(PortalSignIn.readReturn("cuebot-portal://signin?state=app.abc", pending) is PortalSignIn.Return.Failed)
    }
}
