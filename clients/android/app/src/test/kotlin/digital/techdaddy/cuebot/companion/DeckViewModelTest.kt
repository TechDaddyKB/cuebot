package digital.techdaddy.cuebot.companion

import mockwebserver3.SocketEffect
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.Color
import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.json
import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.sse
import digital.techdaddy.cuebot.companion.data.ConnectionStatus
import digital.techdaddy.cuebot.companion.ui.deck.DeckLayout
import digital.techdaddy.cuebot.companion.ui.deck.DeckViewModel
import digital.techdaddy.cuebot.companion.ui.deck.titleBacking
import kotlinx.coroutines.runBlocking
import mockwebserver3.MockResponse
import java.util.concurrent.TimeUnit
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test

class DeckViewModelTest {
    @get:Rule val cuebot = FakeCuebot()

    private val state = """{"id":"d1","name":"Main deck","rows":2,"columns":3,"page":0,"pageCount":2,
        "items":[{"id":"i1","row":0,"column":0,"title":"Mute","value":"on"}]}""".replace("\n", "")

    private fun oneDeck() {
        cuebot.route("GET /api/v1/decks", json("""{"decks":[{"id":"d1","name":"Main deck","enabled":true},{"id":"d2","name":"Off","enabled":false}]}"""))
        cuebot.route("GET /deck/d1/events", sse("event: state\ndata: $state\n\nevent: notify\ndata: {\"title\":\"Hello\",\"description\":\"From Cuebot\"}\n\n"))
        cuebot.route("POST /deck/d1/press", json("{}"))
        cuebot.route("POST /deck/d1/page", json("{}"))
    }

    private fun viewModel() = cuebot.viewModel { DeckViewModel(cuebot.connection, cuebot.store, cuebot.foreground) }

    @Test fun opensTheOnlyEnabledDeckAndShowsItLive() {
        oneDeck()
        val vm = viewModel()
        cuebot.pair()
        eventually("deck view") { vm.state.value.view != null }
        val s = vm.state.value
        assertEquals(listOf("d1"), s.decks.map { it.id })
        assertEquals("Mute", s.view?.items?.single()?.title)
        assertEquals("d1", cuebot.store["deckId"])
        eventually("notification") { vm.state.value.notification?.title == "Hello" }
        val stream = cuebot.requests.first { it.url.encodedPath == "/deck/d1/events" }
        assertEquals("dk", stream.headers["X-Cuebot-Deck-Token"])
        assertEquals("dk", stream.url.queryParameter("token"))
    }

    @Test fun pressesAndPagesGoToTheDeck() = runBlocking {
        oneDeck()
        val vm = viewModel()
        cuebot.pair()
        eventually("deck view") { vm.state.value.view != null }
        assertEquals(DeckViewModel.PressResult.Ok, vm.press(vm.state.value.view!!.items.single()))
        val press = cuebot.requests.last { it.url.encodedPath == "/deck/d1/press" }
        assertEquals("""{"item":"i1"}""", press.body?.utf8())
        vm.page(1)
        eventually("page") { cuebot.requested("POST /deck/d1/page") == 1 }
        cuebot.route("POST /deck/d1/press", json("boom", 500))
        assertEquals(DeckViewModel.PressResult.Failed, vm.press(vm.state.value.view!!.items.single()))
    }

    @Test fun staleSavedIdOffersAChoice() {
        cuebot.store.put("deckId", "gone")
        cuebot.route("GET /api/v1/decks", json("""[{"id":"a"},{"id":"b"}]"""))
        val vm = viewModel()
        cuebot.pair()
        eventually("chooser") { vm.state.value.needsChoice }
        assertNull(vm.state.value.deckId)
        assertEquals(0, cuebot.requested("GET /deck/gone/events"))
    }

    @Test fun disabledSavedIdOpensOnlyEnabledDeck() {
        cuebot.store.put("deckId", "d2")
        oneDeck()
        val vm = viewModel()
        cuebot.pair()
        eventually("replacement") { vm.state.value.view?.id == "d1" }
        assertEquals("d1", cuebot.store["deckId"])
    }

    @Test fun severalDecksWaitForAChoice() {
        cuebot.route("GET /api/v1/decks", json("""[{"id":"d1","name":"One"},{"id":"d2","name":"Two"}]"""))
        cuebot.route("GET /deck/d2/events", sse("event: state\ndata: {\"id\":\"d2\",\"name\":\"Two\"}\n\n"))
        val vm = viewModel()
        cuebot.pair()
        eventually("deck list") { vm.state.value.decks.size == 2 }
        assertTrue(vm.state.value.needsChoice)
        vm.open("d2")
        eventually("deck two") { vm.state.value.view?.name == "Two" }
    }

    @Test fun aDeckMadeInCuebotShowsUpWithoutReopeningTheApp() {
        oneDeck()
        val lists = java.util.concurrent.atomic.AtomicInteger()
        cuebot.route("GET /api/v1/decks") {
            if (lists.getAndIncrement() == 0) json("""{"decks":[{"id":"d1","name":"Main deck","enabled":true}]}""")
            else json("""{"decks":[{"id":"d1","name":"Main deck","enabled":true},{"id":"d2","name":"Second","enabled":true}]}""")
        }
        // The notice comes half a second after the stream opens, once the first list has loaded.
        val notice = "event: decks.changed\ndata: {\"type\":\"decks.changed\",\"args\":{\"revision\":1}}\n\n"
        val opening = ":" + "x".repeat(notice.length) + "\n\n"
        cuebot.route("GET /api/v1/events", MockResponse.Builder().addHeader("Content-Type", "text/event-stream").body(opening + notice)
            .throttleBody(opening.length.toLong(), 500, TimeUnit.MILLISECONDS).build())
        val vm = viewModel()
        cuebot.pair()
        eventually("deck view") { vm.state.value.view != null }
        eventually("second deck") { vm.state.value.decks.size == 2 }
        assertEquals("d1", vm.state.value.deckId)   // still on the deck that was open
        assertEquals("decks.changed", cuebot.requests.last { it.url.encodedPath == "/api/v1/events" }.url.queryParameter("types"))
    }

    @Test fun noDecksSaysHowToMakeOne() {
        cuebot.route("GET /api/v1/decks", json("""{"decks":[]}"""))
        val vm = viewModel()
        cuebot.pair()
        eventually("error") { vm.state.value.decksError?.contains("Buttons › Phone & Web Decks") == true }
    }

    @Test fun theDecksLoadOnceCuebotCanBeReachedAgain() {
        cuebot.route("GET /api/v1/decks", json("unreachable", 503))
        val vm = viewModel()
        cuebot.pair()
        eventually("error") { vm.state.value.decksError != null }
        eventually("connection check") { cuebot.connection.status.value is ConnectionStatus.Online }
        oneDeck()
        cuebot.connection.check()   // what Retry does
        eventually("deck view") { vm.state.value.view != null }
        assertNull(vm.state.value.decksError)
    }

    @Test fun aMissingDeckTokenAsksToPairAgain() {
        oneDeck()
        cuebot.route("GET /deck/d1/events", json("Deck token required", 401))
        val vm = viewModel()
        cuebot.pair()
        eventually("deck alone refused") { vm.state.value.deckNeedsPairing && cuebot.connection.status.value is ConnectionStatus.Online }
        assertNull(vm.state.value.view)
        // The API token still works, so the next connection check says "online" again: the Deck tab itself must keep
        // saying why it cannot show the deck instead of loading for ever.
        cuebot.connection.check()
        eventually("online again") { cuebot.connection.status.value is ConnectionStatus.Online }
        assertEquals("The deck code changed. Pair again with a fresh code.", vm.state.value.deckError)
        assertTrue(vm.state.value.deckNeedsPairing)
    }

    @Test fun retryFromTheDeckCardStartsLiveUpdatesWithoutChangingTheSession() {
        cuebot.route("GET /api/v1/decks", json("busy", 503))
        val vm = viewModel()
        cuebot.pair()
        eventually { vm.state.value.decksError != null && cuebot.connection.status.value is ConnectionStatus.Online }
        val session = cuebot.connection.session.value
        oneDeck()
        vm.refreshDecks()
        eventually { vm.state.value.view?.id == "d1" }
        assertTrue(session === cuebot.connection.session.value)
    }

    @Test fun aButtonRemovedInCuebotDoesNotCloseTheDeck() = runBlocking {
        oneDeck()
        cuebot.route("POST /deck/d1/press", json("""{"error":"not found"}""", 404))
        val vm = viewModel()
        cuebot.pair()
        eventually { vm.state.value.view != null }
        assertEquals(DeckViewModel.PressResult.Failed, vm.press(vm.state.value.view!!.items.single()))
        eventually("says which button") { vm.state.value.notification?.title?.endsWith("is no longer on this deck.") == true }
        assertEquals("d1", vm.state.value.view?.id)
        assertNull(vm.state.value.deckError)
    }

    @Test fun pressingOnARemovedDeckSaysSo() = runBlocking {
        oneDeck()
        val vm = viewModel()
        cuebot.pair()
        eventually { vm.state.value.view != null }
        cuebot.route("POST /deck/d1/press", json("""{"error":"not found"}""", 404))
        cuebot.route("GET /api/v1/decks", json("""{"decks":[]}"""))
        assertEquals(DeckViewModel.PressResult.Failed, vm.press(vm.state.value.view!!.items.single()))
        eventually("deck gone") { vm.state.value.noDecks && vm.state.value.view == null }
        eventually { vm.state.value.notification?.title == "This deck is off or was removed." }
    }

    @Test fun aPageChangeCutOffAfterItArrivedIsNotSentAgain() {
        oneDeck()
        cuebot.route("POST /deck/d1/page", MockResponse.Builder().onResponseStart(SocketEffect.ShutdownConnection).build())
        val vm = viewModel()
        cuebot.pair()
        eventually { vm.state.value.view != null }
        vm.page(1)
        eventually { vm.state.value.notification?.title == "Couldn’t change page. Try again." }
        Thread.sleep(500)
        assertEquals(1, cuebot.requested("POST /deck/d1/page"))
    }

    @Test fun failedPageChangeDoesNotReplay() {
        oneDeck()
        cuebot.route("POST /deck/d1/page", json("busy", 500))
        val vm = viewModel()
        cuebot.pair()
        eventually { vm.state.value.view != null }
        vm.page(1)
        eventually { vm.state.value.notification?.title == "Couldn’t change page. Try again." }
        assertEquals(1, cuebot.requested("POST /deck/d1/page"))
    }

    @Test fun theStreamClosesInTheBackground() {
        oneDeck()
        val vm = viewModel()
        cuebot.pair()
        eventually("deck view") { vm.state.value.view != null }
        cuebot.foreground.value = false
        Thread.sleep(300)
        val before = cuebot.requested("GET /deck/d1/events")
        cuebot.foreground.value = true
        eventually("reopened") { cuebot.requested("GET /deck/d1/events") > before }
    }
}

class DeckLayoutTest {
    @Test fun cellsFitAndCentre() {
        val l = DeckLayout.of(width = 400f, height = 800f, rows = 3, columns = 5, gap = 8f, padding = 16f)
        assertEquals((400f - 32f - 32f) / 5, l.cellWidth, 0.01f)
        assertEquals(1.6f * l.cellWidth, l.cellHeight, 0.01f)
        assertEquals(16f, l.x(0), 0.01f)
        assertEquals(400f - 16f, l.x(4) + l.cellWidth, 0.01f)
        assertEquals((800f - (3 * l.cellHeight + 16f)) / 2, l.y(0), 0.01f)
    }

    @Test fun wideScreensCapCellAspectRatio() {
        val l = DeckLayout.of(width = 2000f, height = 400f, rows = 2, columns = 2, gap = 0f, padding = 0f)
        assertEquals(200f, l.cellHeight, 0.01f)
        assertEquals(320f, l.cellWidth, 0.01f)
    }

    @Test fun onlyHardToReadTitlesGetAPatch() {
        assertEquals(0f, titleBacking(Color.White, Color(0xFF1565C0), picture = false), 0f)
        assertEquals(0f, titleBacking(Color.Black, Color.White, picture = false), 0f)
        assertTrue(titleBacking(Color.White, Color(0xFFEF6C00), picture = false) == 0f || contrastOn(Color.White, Color(0xFFEF6C00)) >= 4.5f)
        assertTrue(titleBacking(Color.White, Color.Black, picture = true) >= 0.55f)
    }

    @Test fun aPatchIsStrongEnoughToReadTheTitle() {
        val hard = listOf(Color.White to Color(0xFFFFB300), Color.White to Color.White, Color.Black to Color.Black,
            Color(0xFF808080) to Color(0xFF808080), Color(0xFF909090) to Color(0xFFB0B0B0), Color.Yellow to Color.White)
        for ((title, background) in hard) {
            val backing = titleBacking(title, background, picture = false)
            assertTrue("$title on $background has no patch", backing > 0f)
            assertTrue("$title on $background reads at ${contrastOn(title, background)}", contrastOn(title, background) >= 4.5f)
        }
    }

    /** The contrast between a title and what is behind it once its patch is drawn. */
    private fun contrastOn(title: Color, background: Color): Float {
        val behind = if (title.luminance() > 0.18f) Color.Black else Color.White
        val seen = lerp(background, behind, titleBacking(title, background, picture = false)).luminance() + 0.05f
        val own = title.luminance() + 0.05f
        return maxOf(seen, own) / minOf(seen, own)
    }

    @Test fun degenerateSizesStayAtZero() {
        val l = DeckLayout.of(width = 10f, height = 10f, rows = 0, columns = 0, gap = 50f, padding = 20f)
        assertEquals(0f, l.cellWidth, 0f)
    }
}
