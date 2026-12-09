package digital.techdaddy.cuebot.companion

import digital.techdaddy.cuebot.companion.data.Connection
import digital.techdaddy.cuebot.companion.data.MemoryKeyValueStore
import digital.techdaddy.cuebot.companion.data.PairedCuebots
import digital.techdaddy.cuebot.companion.data.TokenCipher
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.ViewModelStore
import androidx.lifecycle.viewModelScope
import digital.techdaddy.cuebot.core.CuebotEndpoint
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.job
import kotlinx.coroutines.joinAll
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.setMain
import kotlinx.coroutines.withTimeout
import mockwebserver3.Dispatcher
import mockwebserver3.MockResponse
import mockwebserver3.MockWebServer
import mockwebserver3.RecordedRequest
import org.junit.rules.ExternalResource
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

/** Reverses the text, so tests can tell a sealed token from a plain one. */
object ReversingCipher : TokenCipher {
    override fun seal(plain: String) = "sealed:" + plain.reversed()
    override fun open(sealed: String) = sealed.removePrefix("sealed:").reversed().takeIf { sealed.startsWith("sealed:") }
}

/**
 * A Cuebot stand-in on MockWebServer: answers by path (method + path → handler), records requests, and gives the
 * ViewModels a real Main dispatcher (one thread) so their coroutines run as in the app. Make ViewModels with
 * [viewModel], so they are cleared, and their coroutines finished, before Main is reset.
 */
@OptIn(ExperimentalCoroutinesApi::class)
class FakeCuebot : ExternalResource() {
    val server = MockWebServer()
    val routes = ConcurrentHashMap<String, (RecordedRequest) -> MockResponse>()
    val requests = CopyOnWriteArrayList<RecordedRequest>()
    private val main = Executors.newSingleThreadExecutor().asCoroutineDispatcher()
    lateinit var scope: CoroutineScope
    val store = MemoryKeyValueStore()
    val foreground = MutableStateFlow(true)
    lateinit var paired: PairedCuebots
    lateinit var connection: Connection
    private val viewModels = ViewModelStore()
    private val viewModelJobs = CopyOnWriteArrayList<Job>()

    override fun before() {
        Dispatchers.setMain(main)
        scope = CoroutineScope(SupervisorJob() + main)
        server.dispatcher = object : Dispatcher() {
            override fun dispatch(request: RecordedRequest): MockResponse {
                requests += request
                val key = "${request.method} ${request.url.encodedPath}"
                return routes[key]?.invoke(request) ?: MockResponse.Builder().code(404).build()
            }
        }
        server.start()
        route("GET /api/v1/status", json("""{"app":{"name":"Cuebot","version":"1.0","instanceId":"inst-1","apiVersion":"v1"}}"""))
        paired = PairedCuebots(store, ReversingCipher)
        connection = Connection(paired, scope)
    }

    override fun after() {
        // resetMain throws if anything is dispatching on Main at that moment, and ViewModel coroutines run there:
        // clear the ViewModels and wait for their coroutines to end (and the connection's) before resetting it.
        viewModels.clear()
        runBlocking {
            withTimeout(5_000) {
                viewModelJobs.joinAll()
                scope.coroutineContext.job.cancelAndJoin()
            }
        }
        server.close()
        Dispatchers.resetMain()
        main.close()
    }

    /** Makes a ViewModel that is cleared when the test ends, as the app's screens clear theirs. */
    fun <T : ViewModel> viewModel(create: () -> T): T {
        val factory = object : ViewModelProvider.Factory {
            @Suppress("UNCHECKED_CAST") override fun <VM : ViewModel> create(modelClass: Class<VM>) = create() as VM
        }
        val vm = ViewModelProvider(viewModels, factory)["vm${viewModelJobs.size}", ViewModel::class.java]
        viewModelJobs += vm.viewModelScope.coroutineContext.job
        @Suppress("UNCHECKED_CAST") return vm as T
    }

    fun endpoint(deckToken: String? = "dk") = CuebotEndpoint("Test", server.hostName, server.port, server.port, "api-token", deckToken)

    fun pair() = paired.pair(endpoint())

    fun route(key: String, handler: (RecordedRequest) -> MockResponse) { routes[key] = handler }
    fun route(key: String, response: MockResponse) { routes[key] = { response } }

    fun requested(key: String) = requests.count { "${it.method} ${it.url.encodedPath}" == key }

    companion object {
        fun json(body: String, code: Int = 200) =
            MockResponse.Builder().code(code).addHeader("Content-Type", "application/json").body(body).build()

        /** An event stream that sends [body] and then stays open (an idle stream) for a while. */
        fun sse(body: String) = MockResponse.Builder().addHeader("Content-Type", "text/event-stream").body(body)
            .throttleBody(body.length.toLong(), 30, TimeUnit.SECONDS).build()

        /** An event stream that opens at once and sends [events] half a second later (once the first loads are done). */
        fun sseLater(events: String): MockResponse {
            val opening = ":" + "x".repeat(events.length) + "\n\n"
            return MockResponse.Builder().addHeader("Content-Type", "text/event-stream").body(opening + events)
                .throttleBody(opening.length.toLong(), 500, TimeUnit.MILLISECONDS).build()
        }

        /** One event as Cuebot sends it on /api/v1/events. */
        fun event(type: String, args: String = "{\"revision\":1}") = "event: $type\ndata: {\"type\":\"$type\",\"args\":$args}\n\n"
    }
}

/** Waits (up to 5 s) for [condition], then fails with [message]. */
fun eventually(message: String = "condition not met", condition: () -> Boolean) {
    val end = System.currentTimeMillis() + 5_000
    while (System.currentTimeMillis() < end) {
        if (condition()) return
        Thread.sleep(20)
    }
    throw AssertionError(message)
}
