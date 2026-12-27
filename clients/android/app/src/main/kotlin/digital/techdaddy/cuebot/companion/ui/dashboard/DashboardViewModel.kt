package digital.techdaddy.cuebot.companion.ui.dashboard

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import digital.techdaddy.cuebot.companion.data.Connection
import digital.techdaddy.cuebot.companion.data.KeyValueStore
import digital.techdaddy.cuebot.companion.data.Session
import digital.techdaddy.cuebot.core.ActionSummary
import digital.techdaddy.cuebot.core.CuebotClient
import digital.techdaddy.cuebot.core.CuebotException
import digital.techdaddy.cuebot.core.Dashboard
import digital.techdaddy.cuebot.core.PointsGoal
import digital.techdaddy.cuebot.core.ProfileInfo
import digital.techdaddy.cuebot.core.ProfileSwitch
import digital.techdaddy.cuebot.core.Profiles
import digital.techdaddy.cuebot.core.SpenderBoard
import digital.techdaddy.cuebot.core.SpenderDays
import digital.techdaddy.cuebot.core.StreamState
import digital.techdaddy.cuebot.core.SubathonState
import digital.techdaddy.cuebot.core.SubathonTimer
import digital.techdaddy.cuebot.core.numberValue
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/**
 * The Dashboard tab: one /api/v1/dashboard snapshot, fetched again whenever a `dashboard.changed` event says the
 * revision moved on, the subathon and goal controls, and the actions pinned for the active Cuebot (kept current by
 * `actions.changed`). `profiles.changed` keeps the profile switcher current.
 */
/** How long the Dashboard waits for Cuebot to come back on another profile. */
private const val SWITCH_WAIT_SECONDS = 30

private const val DASHBOARD_CHANGED = "dashboard.changed"

class DashboardViewModel(
    private val connection: Connection,
    private val store: KeyValueStore,
    foreground: StateFlow<Boolean>,
) : ViewModel() {
    @Serializable
    data class Pinned(val id: String, val name: String, val askFirst: Boolean = false)

    /** What Cuebot answered for [days]: null [boards] until the first answer; [failed] when the last question got none. */
    data class PickedSpenders(val days: SpenderDays, val boards: Map<String, SpenderBoard>? = null, val failed: Boolean = false)

    sealed interface RunResult {
        data object Started : RunResult
        data class Failed(val message: String) : RunResult
    }

    data class UiState(
        val dashboard: Dashboard? = null,
        /** Cuebot answered 404: it is older than the dashboard endpoint (the Deck tab still works). */
        val tooOld: Boolean = false,
        val error: String? = null,
        val streamState: StreamState = StreamState.Connecting,
        val refreshing: Boolean = false,
        /** The last control that failed, shown above the cards. */
        val controlError: String? = null,
        val pinned: List<Pinned> = emptyList(),
        val available: List<ActionSummary> = emptyList(),
        val actionsLoading: Boolean = false,
        val controlTarget: String? = null,
        val actionsError: String? = null,
        /** The streamer profiles (personas), when Cuebot has them. */
        val profiles: Profiles? = null,
        /** A switch this phone asked for, until Cuebot is back on that profile. */
        val switchingTo: ProfileInfo? = null,
        /** The top spenders for days picked in the calendar; null while a fixed period shows. */
        val picked: PickedSpenders? = null,
        /** The dates last shown for "Since date" and for "Date range", so the calendar opens on them again. */
        val lastSince: SpenderDays? = null,
        val lastRange: SpenderDays? = null,
    ) {
        /** The profile row shows once there is more than one profile to switch between. */
        val showsProfiles: Boolean get() = (profiles?.profiles?.size ?: 0) > 1
        val isReconnecting: Boolean get() = streamState is StreamState.Reconnecting
    }

    private val json = Json { ignoreUnknownKeys = true }
    private val _state = MutableStateFlow(UiState())
    val state: StateFlow<UiState> = _state
    private var session: Session? = null
    /** Fetch requests while live: conflated, so a burst of events becomes one more fetch. */
    private var refreshRequests: Channel<Unit>? = null

    init {
        viewModelScope.launch {
            combine(connection.session, foreground) { s, fg -> s to fg }.collectLatest { (s, fg) ->
                if (s !== session) {
                    session = s
                    _state.value = UiState(pinned = s?.let { loadPinned(it.cuebotId) } ?: emptyList())
                }
                if (s == null || !fg) return@collectLatest
                live(s)
            }
        }
    }

    private suspend fun live(s: Session) = coroutineScope {
        fetch(s)
        if (_state.value.tooOld) return@coroutineScope
        val requests = Channel<Unit>(Channel.CONFLATED)
        val actionSyncs = Channel<Unit>(Channel.CONFLATED)
        val profileReloads = Channel<Unit>(Channel.CONFLATED)
        refreshRequests = requests
        launch { for (unused in requests) fetch(s) }
        launch { for (unused in actionSyncs) syncActions(s) }
        launch { for (unused in profileReloads) fetchProfiles(s) }
        try {
            s.client.apiEvents(listOf(DASHBOARD_CHANGED, CuebotClient.ACTIONS_CHANGED, CuebotClient.PROFILES_CHANGED)) { st ->
                val was = _state.value.isReconnecting
                _state.update { it.copy(streamState = st) }
                if (st == StreamState.Connected) {
                    if (was || _state.value.dashboard == null) requests.trySend(Unit)   // catch up on what was missed
                    // A fresh start for "which pinned actions were deleted": a deletion is only seen while connected,
                    // and after a profile switch Cuebot lists the other profile's actions.
                    knownActions = null
                    actionSyncs.trySend(Unit)
                }
            }.collect { event ->
                when (event.apiEvent.type) {
                    CuebotClient.ACTIONS_CHANGED -> actionSyncs.trySend(Unit)
                    CuebotClient.PROFILES_CHANGED -> profileReloads.trySend(Unit)
                    else -> {
                        val revision = event.apiEvent.args["revision"].numberValue()?.toLong() ?: Long.MAX_VALUE
                        if (revision > (_state.value.dashboard?.revision ?: -1)) requests.trySend(Unit)
                    }
                }
            }
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            connection.report(e)
            _state.update { it.copy(error = e.message) }
        } finally {
            refreshRequests = null
            requests.close()
            actionSyncs.close()
            profileReloads.close()
        }
    }

    private suspend fun fetch(s: Session) {
        _state.update { it.copy(refreshing = true) }
        fetchProfiles(s)
        try {
            val snapshot = s.client.dashboard()
            _state.update { st ->
                val old = st.dashboard
                val newer = old == null || snapshot.revision >= old.revision || snapshot.instanceId != old.instanceId
                // Another profile, or an older Cuebot, may not know picked days.
                st.copy(dashboard = if (newer) snapshot else old, error = null, picked = st.picked.takeIf { snapshot.topSpenders.canPickDays })
            }
            fetchPicked(s)
        } catch (e: CuebotException.NotFound) {
            _state.update { it.copy(tooOld = true) }
        } catch (e: CuebotException) {
            connection.report(e)
            _state.update { it.copy(error = e.message) }
        } finally {
            _state.update { it.copy(refreshing = false) }
        }
    }

    /** Counts top spenders for [days] from now on; null goes back to the fixed periods. */
    fun pickDays(days: SpenderDays?) {
        _state.update { st ->
            when {
                days == null -> st.copy(picked = null)
                // The same dates again (Try again): what is on screen may stay until the answer.
                days == st.picked?.days -> st.copy(picked = st.picked.copy(failed = false))
                else -> st.copy(picked = PickedSpenders(days))
            }.let { if (days == null) it else if (days.to == null) it.copy(lastSince = days) else it.copy(lastRange = days) }
        }
        val s = session ?: return
        if (days != null) viewModelScope.launch { fetchPicked(s, days) }
    }

    /** Answers can overtake each other; only a newer request than the one on screen may replace it. */
    private var pickedAsked = 0
    private var pickedShown = 0

    private suspend fun fetchPicked(s: Session, days: SpenderDays? = _state.value.picked?.days) {
        if (days == null || days != _state.value.picked?.days) return   // other days were picked before this began
        val request = ++pickedAsked
        val boards = try {
            s.client.spenders(days)
        } catch (e: CuebotException) {
            connection.report(e)
            null
        }
        if (session !== s || request < pickedShown) return
        pickedShown = request
        _state.update { st ->
            val now = st.picked
            if (now?.days != days) st   // other days were picked meanwhile
            else st.copy(picked = if (boards != null) PickedSpenders(days, boards) else now.copy(failed = true))
        }
    }

    /** The profiles, best effort: the Dashboard works without them. A switch is done once Cuebot is back on its profile. */
    private suspend fun fetchProfiles(s: Session) {
        val profiles = try {
            s.client.profiles()
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            return
        }
        _state.update { st ->
            val arrived = st.switchingTo != null && profiles?.current?.id == st.switchingTo.id
            st.copy(profiles = profiles, switchingTo = if (arrived) null else st.switchingTo)
        }
    }

    /**
     * Asks Cuebot to switch to [profile] (with [force], even while live). On [ProfileSwitch.Switching] Cuebot restarts;
     * the event stream reconnects and the Dashboard follows. A failure comes back as its message.
     */
    suspend fun switchProfile(profile: ProfileInfo, force: Boolean = false): Result<ProfileSwitch> {
        val client = session?.client ?: return Result.failure(IllegalStateException("Not paired"))
        return try {
            val outcome = client.activateProfile(profile.id, force)
            if (outcome == ProfileSwitch.Switching) {
                _state.update { it.copy(switchingTo = profile) }
                session?.let { s -> viewModelScope.launch { followSwitch(s, profile) } }
            }
            Result.success(outcome)
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            connection.report(e)
            Result.failure(e)
        }
    }

    /**
     * Cuebot restarts on the other profile: asks for the profiles every second until it answers on [target] (at most
     * [SWITCH_WAIT_SECONDS]), then loads the Dashboard again. The event stream reconnects by itself, but a restart can
     * be quicker than it notices.
     */
    private suspend fun followSwitch(s: Session, target: ProfileInfo) {
        repeat(SWITCH_WAIT_SECONDS) {
            delay(1_000)
            if (session !== s) return
            fetchProfiles(s)
            if (_state.value.switchingTo == null) {
                fetch(s)
                return
            }
        }
        _state.update {
            it.copy(switchingTo = null, controlError = "Cuebot has not come back on ${target.name} yet. Pull down to refresh.")
        }
    }

    /** Pull to refresh. */
    fun refresh() {
        val requests = refreshRequests
        if (requests != null) requests.trySend(Unit) else session?.let { s -> viewModelScope.launch { fetch(s) } }
    }

    // Controls

    fun subathon(timer: SubathonTimer, command: CuebotClient.SubathonCommand) = control("timer-${timer.id}") { it.subathon(timer.id, command) }
    fun addTime(timer: SubathonTimer, seconds: Double) = control("timer-${timer.id}") { it.subathonTime(timer.id, add = seconds) }
    fun setMultiplier(timer: SubathonTimer, value: Double) = control("timer-${timer.id}") { it.subathonMultiplier(timer.id, value) }
    fun addPoints(goal: PointsGoal, points: Double) = control("goal-${goal.id}") { it.goalPoints(goal.id, add = points) }
    fun setPoints(goal: PointsGoal, points: Double) = control("goal-${goal.id}") { it.goalPoints(goal.id, set = points) }
    fun setMultiplier(goal: PointsGoal, value: Double) = control("goal-${goal.id}") { it.goalMultiplier(goal.id, value) }
    fun reset(goal: PointsGoal) = control("goal-${goal.id}") { it.goalReset(goal.id) }

    private fun control(target: String, call: suspend (CuebotClient) -> SubathonState) {
        val s = session ?: return
        viewModelScope.launch {
            try {
                val subathon = call(s.client)
                if (session !== s) return@launch
                _state.update { st ->
                    val board = st.dashboard
                    val apply = board != null && (subathon.timers.isNotEmpty() || subathon.goals.isNotEmpty())
                    st.copy(dashboard = if (apply) board.copy(subathon = subathon) else board, controlError = null)
                }
            } catch (e: CuebotException) {
                connection.report(e)
                if (session === s) _state.update { it.copy(controlError = e.message, controlTarget = target) }
            }
        }
    }

    // Quick actions

    /** The Cuebot's actions, for choosing which to pin. */
    fun fetchActions() {
        val s = session ?: return
        _state.update { it.copy(actionsLoading = true, actionsError = null) }
        viewModelScope.launch {
            try {
                loadActions(s)
            } catch (e: CuebotException) {
                if (s === session) _state.update { it.copy(actionsError = e.message) }
            } finally {
                if (s === session) _state.update { it.copy(actionsLoading = false) }
            }
        }
    }

    /** Ids of the actions Cuebot listed last on this connection; null until it has listed them. */
    @Volatile private var knownActions: Set<String>? = null

    /** Background version of [fetchActions] for `actions.changed`: an error leaves the pinned list as it is. */
    private suspend fun syncActions(s: Session) {
        try {
            loadActions(s)
        } catch (e: CancellationException) {
            throw e
        } catch (e: CuebotException) {
            connection.report(e)
        }
    }

    /**
     * Lists the actions and keeps the pinned ones current: renamed ones (an action keeps its id) get the new name, and
     * one that was in the last list on this connection but is gone now was deleted in Cuebot, so it is unpinned. A
     * pinned action missing from the first list is kept, as it may belong to another profile.
     */
    private suspend fun loadActions(s: Session) {
        val actions = s.client.actions().sortedWith(compareBy({ it.group }, { it.name }))
        if (session !== s) return
        val ids = actions.mapTo(HashSet()) { it.id }
        val known = knownActions
        knownActions = ids
        updatePinned { list ->
            list.mapNotNull { p ->
                val action = actions.firstOrNull { it.id == p.id }
                when {
                    action != null -> p.copy(name = action.name)
                    known != null && p.id in known -> null
                    else -> p
                }
            }
        }
        _state.update { it.copy(available = actions, actionsError = null) }
    }

    fun isPinned(id: String) = _state.value.pinned.any { it.id == id }

    fun unpin(id: String) = updatePinned { list -> list.filterNot { it.id == id } }

    fun toggle(action: ActionSummary) = updatePinned { list ->
        if (list.any { it.id == action.id }) list.filter { it.id != action.id } else list + Pinned(action.id, action.name)
    }

    fun setAskFirst(id: String, askFirst: Boolean) = updatePinned { list -> list.map { if (it.id == id) it.copy(askFirst = askFirst) else it } }

    fun move(id: String, by: Int) = updatePinned { list ->
        val from = list.indexOfFirst { it.id == id }
        val to = (from + by).coerceIn(0, list.lastIndex)
        if (from < 0 || from == to) list else list.toMutableList().apply { add(to, removeAt(from)) }
    }

    suspend fun run(action: Pinned): RunResult {
        val s = session ?: return RunResult.Failed("Not connected")
        return try {
            s.client.runAction(action.id)
            RunResult.Started
        } catch (e: CuebotException.NotFound) {
            RunResult.Failed("${action.name} no longer exists in Cuebot.")
        } catch (e: CuebotException) {
            connection.report(e)
            RunResult.Failed(e.message ?: "")
        }
    }

    private fun loadPinned(cuebotId: String): List<Pinned> =
        store["quickActions.$cuebotId"]?.let { runCatching { json.decodeFromString<List<Pinned>>(it) }.getOrNull() } ?: emptyList()

    private fun updatePinned(change: (List<Pinned>) -> List<Pinned>) {
        val id = session?.cuebotId ?: return
        val before = _state.value.pinned
        _state.update { it.copy(pinned = change(it.pinned)) }
        if (_state.value.pinned == before) return
        store.put("quickActions.$id", json.encodeToString(_state.value.pinned))
    }
}
