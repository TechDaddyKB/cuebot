package digital.techdaddy.cuebot.companion.ui.mod

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import digital.techdaddy.cuebot.companion.Alert
import digital.techdaddy.cuebot.companion.AlertMemory
import digital.techdaddy.cuebot.companion.data.Connection
import digital.techdaddy.cuebot.companion.data.KeyValueStore
import digital.techdaddy.cuebot.companion.data.Session
import digital.techdaddy.cuebot.core.ChangeDecision
import digital.techdaddy.cuebot.core.CuebotClient
import digital.techdaddy.cuebot.core.CuebotException
import digital.techdaddy.cuebot.core.PendingChange
import digital.techdaddy.cuebot.core.StreamState
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

/**
 * The streamer's side: mods' changes that wait for an OK on the paired Cuebot (GET /api/v1/portal/changes), approved
 * or rejected from the phone (docs/design/MOD_PORTAL_PLAN.md, section 5). While the app is on screen the queue is
 * loaded again on each `approvals.changed` event, and every [fallbackInterval] in case one was missed; a Cuebot from
 * before that event is asked every [interval]. Approving something the streamer changed since the mod asked needs a
 * second tap, as on the desktop.
 */
class ApprovalsViewModel(
    private val connection: Connection,
    visible: StateFlow<Boolean>,
    private val interval: Long = 5_000,
    private val fallbackInterval: Long = 60_000,
    alert: (Alert) -> Unit = {},
    /** Where the announced ids are kept, so a restart does not announce them again (none in tests). */
    seen: KeyValueStore? = null,
) : ViewModel() {
    /** Each new item alerts once (a notification), also while the deck fills the screen. */
    private val alerts = AlertMemory(seen, "alerts.seen.approvals", alert = alert)

    data class UiState(
        val pending: List<PendingChange> = emptyList(),
        /** False until the first answer (and for a Cuebot without the mod portal). */
        val loaded: Boolean = false,
        /** Cuebot answered 404: it is older than the approval queue on the REST API. */
        val tooOld: Boolean = false,
        /** Changes that changed since the mod asked: the next approve uses the mod's version anyway. */
        val conflicts: Set<String> = emptySet(),
        val message: String? = null,
        val unavailable: String? = null,
        val deciding: Set<String> = emptySet(),
        val messageId: String? = null,
    )

    private val _state = MutableStateFlow(UiState())
    val state: StateFlow<UiState> = _state

    /** Cuebot sends `approvals.changed` (its queue has a revision), so polling can be slow. */
    @Volatile private var live = false

    init {
        viewModelScope.launch {
            var previous: Session? = null
            combine(connection.session, visible) { s, v -> s to v }.collectLatest { (s, v) ->
                if (s !== previous) { _state.value = UiState(); live = false; previous = s }
                if (s == null || !v) return@collectLatest
                coroutineScope {
                    val wakes = Channel<Unit>(Channel.CONFLATED)
                    launch { watch(s, wakes) }
                    while (true) {
                        refresh()
                        withTimeoutOrNull(if (live) fallbackInterval else interval) { wakes.receive() }
                    }
                }
            }
        }
    }

    /** Wakes the loop on each `approvals.changed`, and after the event stream reconnects (one may have been missed). */
    private suspend fun watch(s: Session, wakes: Channel<Unit>) {
        var dropped = false
        try {
            s.client.apiEvents(listOf(CuebotClient.APPROVALS_CHANGED)) { st ->
                if (st is StreamState.Reconnecting) dropped = true
                else if (st == StreamState.Connected && dropped) {
                    dropped = false
                    wakes.trySend(Unit)
                }
            }.collect { wakes.trySend(Unit) }
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            // No event stream: the loop keeps asking every interval.
        }
    }

    suspend fun refresh() {
        val client = connection.session.value?.client ?: return
        try {
            val queue = client.portalQueue()
            val pending = queue.changes
            live = queue.live
            alerts.update(pending, { it.id }) { c ->
                if (c.isRequest) Alert("request-${c.id}", "Cuebot needs a yes", c.summary)
                else Alert("change-${c.id}", "A mod's change is waiting for you", c.summary)
            }
            _state.update { s -> s.copy(pending = pending, loaded = true, unavailable = null, tooOld = false, conflicts = s.conflicts.filterTo(mutableSetOf()) { id -> pending.any { it.id == id } }) }
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException.NotFound) {
            _state.update { it.copy(loaded = true, unavailable = null, tooOld = true, pending = emptyList()) }
        } catch (e: CuebotException) {
            connection.report(e)
            // Cuebot answers 503 when the mod portal is not set up: nothing to approve.
            _state.update {
                if (e is CuebotException.Http && e.status == 503) it.copy(loaded = true, pending = emptyList(), unavailable = "Mod portal isn’t set up.")
                else it.copy(unavailable = "Couldn’t check what’s waiting.")
            }
        }
    }

    fun approve(change: PendingChange) = decide(change, approve = true)

    fun reject(change: PendingChange) = decide(change, approve = false)

    private fun decide(change: PendingChange, approve: Boolean) {
        val client = connection.session.value?.client ?: return
        if (change.id in _state.value.deciding || change !in _state.value.pending) return
        _state.update { it.copy(deciding = it.deciding + change.id) }
        val force = approve && change.id in _state.value.conflicts
        viewModelScope.launch {
            try {
                val d = client.decideChange(change.id, approve, force)
                if (connection.session.value?.client !== client) return@launch
                val message = when (d.result) {
                    ChangeDecision.Result.Applied -> if (change.isRequest) "Done." else "Approved: it is live now."
                    ChangeDecision.Result.Failed -> "Cuebot tried, but it did not work. The desktop log says why."
                    ChangeDecision.Result.Rejected -> "Rejected. Nothing changed."
                    ChangeDecision.Result.Conflict -> "'${change.target}' changed since ${change.member} asked. Approve anyway replaces your version."
                    ChangeDecision.Result.NotPending -> noLongerPending(change)
                }
                _state.update { s ->
                    val conflicts = if (d.result == ChangeDecision.Result.Conflict) s.conflicts + change.id else s.conflicts - change.id
                    s.copy(pending = d.pending, conflicts = conflicts, message = message, messageId = change.id)
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: CuebotException) {
                if (connection.session.value?.client !== client) return@launch
                connection.report(e)
                _state.update { it.copy(messageId = change.id, message = if (e is CuebotException.NotFound) noLongerPending(change) else e.message) }
                refresh()
            } finally {
                if (connection.session.value?.client === client) _state.update { it.copy(deciding = it.deciding - change.id) }
            }
        }
    }

    private fun noLongerPending(change: PendingChange): String = when {
        change.expires <= 0 -> "That change was already decided, or it expired."
        change.expires <= System.currentTimeMillis() -> "That request expired."
        else -> "That request was already decided."
    }

    fun clearMessage() = _state.update { it.copy(message = null) }
}
