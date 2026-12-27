package digital.techdaddy.cuebot.companion.ui.deck

import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.distinctUntilChanged
import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import digital.techdaddy.cuebot.companion.data.Connection
import digital.techdaddy.cuebot.companion.data.KeyValueStore
import digital.techdaddy.cuebot.companion.data.Session
import digital.techdaddy.cuebot.core.CuebotException
import digital.techdaddy.cuebot.core.DeckItem
import digital.techdaddy.cuebot.core.DeckNotification
import digital.techdaddy.cuebot.core.DeckSummary
import digital.techdaddy.cuebot.core.DeckView
import digital.techdaddy.cuebot.core.StreamState
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

/** The Deck tab: the list of decks, the chosen one's live view, presses, pages and notifications. */
class DeckViewModel(
    private val connection: Connection,
    private val store: KeyValueStore,
    foreground: StateFlow<Boolean>,
) : ViewModel() {
    enum class PressResult { Ok, Failed }

    data class UiState(
        val decks: List<DeckSummary> = emptyList(),
        val noDecks: Boolean = false,
        val decksError: String? = null,
        /** Why the chosen deck cannot be shown (a deck token Cuebot no longer accepts, a deck that is gone). */
        val deckError: String? = null,
        /** The deck error is a rejected deck token: pairing again fixes it. */
        val deckNeedsPairing: Boolean = false,
        val loaded: Boolean = false,
        val deckId: String? = null,
        val view: DeckView? = null,
        val streamState: StreamState = StreamState.Connecting,
        val notification: DeckNotification? = null,
    ) {
        val isReconnecting: Boolean get() = streamState is StreamState.Reconnecting
        val needsChoice: Boolean get() = view == null && decks.size > 1 && deckId == null
    }

    private val _state = MutableStateFlow(UiState(deckId = store[DECK_KEY]))
    val state: StateFlow<UiState> = _state
    private val chosen = MutableStateFlow(store[DECK_KEY])
    private val retries = MutableStateFlow(0)
    private var session: Session? = null
    private var notificationJob: Job? = null

    init {
        viewModelScope.launch {
            combine(connection.session, foreground) { s, fg -> s to fg }.collectLatest { (s, fg) ->
                if (s !== session) {
                    session = s
                    _state.update { UiState(deckId = chosen.value) }
                }
                if (s == null || !fg) return@collectLatest
                coroutineScope {
                    launch { watchDeckList(s) }
                    // Without a deck to show (Cuebot was unreachable, or has no decks yet), try again as soon as the
                    // connection check passes again (Retry, or coming back online) and every RETRY_MS meanwhile; the
                    // session stays the same through all of that, so nothing else would reload the list.
                    launch {
                        while (true) {
                            val before = connection.successfulChecks.value
                            if (loadDecks(s)) break
                            withTimeoutOrNull(RETRY_MS) { connection.successfulChecks.first { it != before } }
                        }
                    }
                    combine(chosen, retries, _state.map { it.decks }.distinctUntilChanged()) { id, retry, decks ->
                        id?.takeIf { decks.any { deck -> deck.id == id } } to retry
                    }.distinctUntilChanged().collectLatest { (id, _) -> if (id != null) stream(s, id) }
                }
            }
        }
    }

    /** True when there is at least one enabled deck to show. */
    private suspend fun loadDecks(s: Session): Boolean {
        return try {
            val decks = s.client.decks().filter { it.enabled }
            if (session !== s) return false
            _state.update {
                it.copy(decks = decks, loaded = true, noDecks = decks.isEmpty(),
                    decksError = if (decks.isEmpty()) "On your computer, open Buttons › Phone & Web Decks. Click + Deck or turn on a deck." else null)
            }
            val id = chosen.value
            when {
                id != null && decks.any { it.id == id } -> {}
                decks.size == 1 -> choose(decks[0].id)
                else -> choose(null)
            }
            decks.isNotEmpty()
        } catch (e: CuebotException) {
            if (session !== s) return false
            connection.report(e)
            _state.update { it.copy(noDecks = false, loaded = true, decksError = e.message) }
            false
        }
    }

    /**
     * Loads the deck list again whenever Cuebot says it changed (a deck added, removed, renamed or turned on or off in
     * Cuebot), and after the event stream reconnects, since a change may have been missed meanwhile.
     */
    private suspend fun watchDeckList(s: Session) = coroutineScope {
        val reloads = Channel<Unit>(Channel.CONFLATED)
        launch { for (unused in reloads) loadDecks(s) }
        var dropped = false
        try {
            s.client.apiEvents(listOf(DECKS_CHANGED)) { st ->
                if (st is StreamState.Reconnecting) dropped = true
                else if (st == StreamState.Connected && dropped) {
                    dropped = false
                    reloads.trySend(Unit)
                }
            }.collect { reloads.trySend(Unit) }
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            // An older Cuebot without the event stream: the list still loads each time the app comes back.
        }
        reloads.close()
    }

    private suspend fun stream(s: Session, id: String) {
        try {
            s.client.deckEvents(id) { st -> _state.update { it.copy(streamState = st) } }.collect { event ->
                when (event.type) {
                    "state" -> DeckView.from(event.json)?.let { view -> _state.update { it.copy(view = view, deckError = null) } }
                    "notify" -> DeckNotification.from(event.json)?.let(::show)
                }
            }
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            // The HTTP deck token is independent of the API pairing.
            if (e is CuebotException.NotFound) loadDecks(s)
            if (chosen.value == id && session === s) deckFailure(e)
        }
    }

    private fun deckFailure(e: CuebotException) {
        val why = when (e) {
            CuebotException.Unauthorized -> "The deck code changed. Pair again with a fresh code."
            CuebotException.NotFound -> "This deck is off or was removed."
            else -> return
        }
        _state.update { it.copy(view = null, deckError = why, deckNeedsPairing = e is CuebotException.Unauthorized) }
    }

    fun retryStream() = retries.update { it + 1 }

    fun refreshDecks() {
        session?.let { current -> viewModelScope.launch { loadDecks(current) } }
    }

    /** Opens a deck (and remembers it). */
    fun open(id: String) {
        if (id == chosen.value && _state.value.deckError != null) {
            _state.update { it.copy(deckError = null) }
            retries.update { it + 1 }
        } else choose(id)
    }

    private fun choose(id: String?) {
        if (chosen.value == id) return
        store.put(DECK_KEY, id)
        _state.update { it.copy(deckId = id, view = null, deckError = null, streamState = StreamState.Connecting) }
        chosen.value = id
    }

    suspend fun press(item: DeckItem): PressResult {
        val s = session ?: return PressResult.Failed
        val deck = _state.value.view?.id ?: chosen.value ?: return PressResult.Failed
        return try {
            s.client.press(deck, item.id)
            PressResult.Ok
        } catch (e: CuebotException) {
            if (session === s && chosen.value == deck) {
                if (e is CuebotException.NotFound) viewModelScope.launch { buttonNotFound(s, deck, item) } else deckFailure(e)
                if (e is CuebotException.Unreachable) show(DeckNotification("Couldn’t confirm ${item.accessibilityName}. Check before trying again."))
            }
            PressResult.Failed
        }
    }

    /** Cuebot says "not found" for a button that is gone and for a deck that is gone: only the second closes the deck. */
    private suspend fun buttonNotFound(s: Session, deck: String, item: DeckItem) {
        loadDecks(s)
        if (session !== s) return
        if (_state.value.decks.none { it.id == deck }) return show(DeckNotification("This deck is off or was removed."))
        show(DeckNotification("${item.accessibilityName} is no longer on this deck."))
        retryStream()
    }

    fun page(delta: Int) {
        val s = session ?: return
        val view = _state.value.view ?: return
        if (view.pageCount <= 1) return
        viewModelScope.launch {
            try {
                s.client.page(view.id, delta)
            } catch (e: CuebotException) {
                if (session === s && chosen.value == view.id) {
                    deckFailure(e)
                    show(DeckNotification("Couldn’t change page. Try again."))
                }
            }
        }
    }

    fun dismissNotification() = _state.update { it.copy(notification = null) }

    private fun show(note: DeckNotification) {
        _state.update { it.copy(notification = note) }
        notificationJob?.cancel()
        notificationJob = viewModelScope.launch {
            delay(4_000)
            _state.update { if (it.notification == note) it.copy(notification = null) else it }
        }
    }

    private companion object {
        const val DECK_KEY = "deckId"
        const val DECKS_CHANGED = "decks.changed"
        const val RETRY_MS = 15_000L
    }
}
