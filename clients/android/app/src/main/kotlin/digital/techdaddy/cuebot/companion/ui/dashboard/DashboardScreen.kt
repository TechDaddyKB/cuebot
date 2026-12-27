package digital.techdaddy.cuebot.companion.ui.dashboard

import androidx.compose.runtime.key
import digital.techdaddy.cuebot.core.SpenderBoard
import digital.techdaddy.cuebot.core.StreamState
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.Shield
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.ui.platform.LocalDensity
import digital.techdaddy.cuebot.companion.ui.margin
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import digital.techdaddy.cuebot.companion.ui.MenuButton
import android.text.format.DateUtils
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.staggeredgrid.LazyVerticalStaggeredGrid
import androidx.compose.foundation.lazy.staggeredgrid.StaggeredGridCells
import androidx.compose.foundation.lazy.staggeredgrid.StaggeredGridItemSpan
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.List
import androidx.compose.material.icons.filled.ArrowDownward
import androidx.compose.material.icons.filled.ArrowUpward
import androidx.compose.material.icons.filled.BarChart
import androidx.compose.material.icons.filled.Bolt
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.EmojiEvents
import androidx.compose.material.icons.filled.Flag
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material.icons.filled.Timer
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import digital.techdaddy.cuebot.companion.AppContainer
import digital.techdaddy.cuebot.companion.ui.ConnectionGate
import digital.techdaddy.cuebot.companion.ui.ReconnectingBar
import digital.techdaddy.cuebot.companion.ui.Unavailable
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.core.ConnectionInfo
import digital.techdaddy.cuebot.core.ConnectionState
import digital.techdaddy.cuebot.core.CuebotClient
import digital.techdaddy.cuebot.core.FeedItem
import digital.techdaddy.cuebot.core.PointsGoal
import digital.techdaddy.cuebot.core.ProfileInfo
import digital.techdaddy.cuebot.core.ProfileSwitch
import digital.techdaddy.cuebot.core.StreamTotals
import digital.techdaddy.cuebot.core.SubathonTimer
import digital.techdaddy.cuebot.core.TopSpenders
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonElement
import java.text.DecimalFormat
import java.time.OffsetDateTime

/** Connections, quick actions, subathon timers, goals, top spenders, stream totals and the activity feed. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DashboardScreen(vm: DashboardViewModel, container: AppContainer, goToSettings: () -> Unit) {
    val state by vm.state.collectAsStateWithLifecycle()
    var editing by rememberSaveable { mutableStateOf(false) }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val showLabel = maxWidth >= 600.dp && LocalDensity.current.fontScale < 1.5f
        Column(Modifier.fillMaxSize()) {
            TopAppBar(
                title = { Text("Dashboard") },
                navigationIcon = { MenuButton() },
                actions = {
                    if (showLabel) {
                        TextButton(onClick = { editing = true }, modifier = Modifier.testTag("edit-quick-actions")) {
                            Icon(Icons.Filled.Bolt, null)
                            Text("Quick actions")
                        }
                    } else IconButton(onClick = { editing = true }, modifier = Modifier.testTag("edit-quick-actions")) {
                        Icon(Icons.Filled.Bolt, contentDescription = "Quick actions")
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = LocalCuebotColors.current.ground),
            )
            ConnectionGate(container, goToSettings) { Content(vm, state) { editing = true } }
        }
    }
    if (editing) QuickActionsEditor(vm, state) { editing = false }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Content(vm: DashboardViewModel, state: DashboardViewModel.UiState, edit: () -> Unit) {
    val dashboard = state.dashboard
    when {
        state.tooOld -> Unavailable(
            Icons.Filled.SystemUpdate, "Update Cuebot",
            "Update Cuebot on your computer to use Dashboard.",
        )
        dashboard != null -> Column {
            if (state.isReconnecting) ReconnectingBar((state.streamState as? StreamState.Reconnecting)?.busy == true)
            PullToRefreshBox(isRefreshing = state.refreshing, onRefresh = vm::refresh, modifier = Modifier.fillMaxSize()) {
                BoxWithConstraints {
                    val width = maxWidth.value.toInt()
                    val groups = listOf(dashboard.subathon.timers.isNotEmpty(), dashboard.subathon.goals.isNotEmpty(),
                        dashboard.topSpenders.periodKeys.isNotEmpty(), dashboard.totals.isNotEmpty()).count { it }
                    val columns = dashboardColumns(width, LocalDensity.current.fontScale, groups)
                    LazyVerticalStaggeredGrid(
                        columns = StaggeredGridCells.Fixed(columns),
                        contentPadding = PaddingValues(margin(maxWidth)),
                        horizontalArrangement = Arrangement.spacedBy(12.dp),
                        verticalItemSpacing = 16.dp,
                        modifier = Modifier.fillMaxSize().testTag("dashboard"),
                    ) {
                        if (state.showsProfiles) item(key = "profile", span = StaggeredGridItemSpan.FullLine) { ProfileCard(vm, state) }
                        if (dashboard.connections.isNotEmpty()) item(key = "connections", span = StaggeredGridItemSpan.FullLine) {
                            ConnectionsStrip(dashboard.connections)
                        }
                        state.controlError?.let { error ->
                            item(key = "error", span = StaggeredGridItemSpan.FullLine) {
                                Row(Modifier.semantics(mergeDescendants = true) { liveRegion = LiveRegionMode.Polite }, verticalAlignment = Alignment.CenterVertically) {
                                    Icon(Icons.Filled.Warning, contentDescription = null, tint = LocalCuebotColors.current.bad, modifier = Modifier.size(16.dp))
                                    Spacer(Modifier.width(6.dp))
                                    Text(error, color = LocalCuebotColors.current.bad, style = MaterialTheme.typography.bodySmall)
                                }
                            }
                        }
                        item(key = "quick", span = StaggeredGridItemSpan.FullLine) { QuickActionsCard(vm, state, width, edit) }
                        val timers = dashboard.subathon.timers
                        val goals = dashboard.subathon.goals
                        val spenders = dashboard.topSpenders
                        if (columns == 2 && (timers.isNotEmpty() || goals.isNotEmpty())) {
                            item(key = "controls") {
                                Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                                    timers.forEach { key("timer-${it.id}") { SubathonCard(vm, it) } }
                                    goals.forEach { key("goal-${it.id}") { GoalCard(vm, it) } }
                                }
                            }
                            item(key = "numbers") {
                                Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                                    if (spenders.periodKeys.isNotEmpty()) TopSpendersCard(vm, state, spenders)
                                    TotalsCard(dashboard.totals)
                                }
                            }
                        } else {
                            items(timers.size, key = { "timer-${timers[it].id}" }) { SubathonCard(vm, timers[it]) }
                            items(goals.size, key = { "goal-${goals[it].id}" }) { GoalCard(vm, goals[it]) }
                            if (spenders.periodKeys.isNotEmpty()) item(key = "spenders") { TopSpendersCard(vm, state, spenders) }
                            item(key = "totals") { TotalsCard(dashboard.totals) }
                        }
                        item(key = "feed", span = StaggeredGridItemSpan.FullLine) { FeedCard(dashboard.feed) }
                    }
                }
            }
        }
        state.error != null -> Unavailable(Icons.Filled.Warning, "Dashboard unavailable", state.error) {
            Button(onClick = vm::refresh) { Text("Retry") }
        }
        else -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                CircularProgressIndicator()
                Spacer(Modifier.size(12.dp))
                Text("Loading the dashboard…", color = LocalCuebotColors.current.muted)
            }
        }
    }
}

/** A card: a titled, rounded group. */
@Composable
fun Card(title: String, icon: ImageVector, modifier: Modifier = Modifier, edit: (() -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    val colors = LocalCuebotColors.current
    Column(
        modifier.fillMaxWidth().background(colors.card, RoundedCornerShape(16.dp)).border(0.5.dp, colors.line, RoundedCornerShape(16.dp)).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(icon, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
            Spacer(Modifier.width(8.dp))
            Text(title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
            if (edit != null) TextButton(onClick = edit) { Text("Edit") }
        }
        content()
    }
}

// Profiles (personas)

/** A profile's colour, like `#8B5CF6`; the accent when it is not one. */
@Composable
private fun profileColor(hex: String): Color =
    runCatching { Color(android.graphics.Color.parseColor(hex)) }.getOrDefault(MaterialTheme.colorScheme.primary)

/**
 * The open profile (persona) with a Switch button: pick another profile, confirm, and Cuebot restarts on it. While a
 * stream is live Cuebot refuses, and the phone asks again before switching anyway.
 */
@Composable
private fun ProfileCard(vm: DashboardViewModel, state: DashboardViewModel.UiState) {
    val colors = LocalCuebotColors.current
    val scope = rememberCoroutineScope()
    val profiles = state.profiles ?: return
    var picking by remember { mutableStateOf(false) }
    var confirming by remember { mutableStateOf<ProfileInfo?>(null) }
    var live by remember { mutableStateOf<Pair<ProfileInfo, String>?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var submitting by remember { mutableStateOf(false) }
    fun switch(profile: ProfileInfo, force: Boolean) {
        if (submitting) return
        submitting = true
        scope.launch {
            error = null
            vm.switchProfile(profile, force)
                .onSuccess { outcome ->
                    when (outcome) {
                        is ProfileSwitch.Live -> live = profile to outcome.message
                        is ProfileSwitch.Busy -> error = outcome.message
                        else -> Unit
                    }
                }
                .onFailure { error = it.message }
            submitting = false
        }
    }
    Row(
        Modifier.fillMaxWidth().background(colors.card, RoundedCornerShape(16.dp)).border(0.5.dp, colors.line, RoundedCornerShape(16.dp))
            .padding(horizontal = 16.dp, vertical = 10.dp).testTag("profile-card"),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        val shown = state.switchingTo ?: profiles.current
        Box(Modifier.size(12.dp).background(profileColor(shown?.color ?: ""), RoundedCornerShape(6.dp)))
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text("Profile", color = colors.muted, style = MaterialTheme.typography.labelSmall)
            Text(
                state.switchingTo?.let { "Switching to ${it.name}…" } ?: profiles.current?.name ?: "",
                fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            error?.let { Text(it, color = colors.bad, style = MaterialTheme.typography.bodySmall) }
        }
        TextButton(onClick = { picking = true }, enabled = !submitting && state.switchingTo == null, modifier = Modifier.testTag("profile-switch")) { Text("Switch") }
    }
    if (picking) {
        AlertDialog(
            onDismissRequest = { picking = false },
            title = { Text("Switch profile") },
            text = {
                Column(Modifier.verticalScroll(rememberScrollState())) {
                    profiles.profiles.forEach { p ->
                        Row(
                            Modifier.fillMaxWidth().heightIn(min = 48.dp)
                                .clickable(enabled = !p.open) { picking = false; confirming = p }.testTag("profile-${p.id}"),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Box(Modifier.size(12.dp).background(profileColor(p.color), RoundedCornerShape(6.dp)))
                            Spacer(Modifier.width(12.dp))
                            Text(p.name, modifier = Modifier.weight(1f), fontWeight = if (p.open) FontWeight.SemiBold else FontWeight.Normal)
                            if (p.open) Text("Open", color = colors.muted, style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
            },
            confirmButton = { TextButton(onClick = { picking = false }) { Text("Close") } },
        )
    }
    confirming?.let { p ->
        AlertDialog(
            onDismissRequest = { confirming = null },
            title = { Text("Switch to ${p.name}?") },
            text = { Text("Cuebot restarts with this profile’s accounts, mods and actions. This takes a few seconds.") },
            confirmButton = { TextButton(onClick = { confirming = null; switch(p, force = false) }, modifier = Modifier.testTag("profile-confirm")) { Text("Switch") } },
            dismissButton = { TextButton(onClick = { confirming = null }) { Text("Cancel") } },
        )
    }
    live?.let { (p, message) ->
        AlertDialog(
            onDismissRequest = { live = null },
            title = { Text(if (profiles.live.isEmpty()) "You are live" else "You are live on ${profiles.live.joinToString()}") },
            text = { Text("$message. Switching to ${p.name} now changes your accounts and actions mid-stream.") },
            confirmButton = { TextButton(onClick = { live = null; switch(p, force = true) }, modifier = Modifier.testTag("profile-force")) { Text("Switch anyway") } },
            dismissButton = { TextButton(onClick = { live = null }) { Text("Cancel") } },
        )
    }
}

// Connections

@Composable
private fun ConnectionsStrip(connections: List<ConnectionInfo>) {
    val colors = LocalCuebotColors.current
    var shown by remember { mutableStateOf<ConnectionInfo?>(null) }
    var all by rememberSaveable { mutableStateOf(false) }
    val hidden = connections.count { it.setUp == false }
    val scroll = rememberScrollState()
    val ordered = visibleConnections(connections, all)
    var stable by remember { mutableStateOf(ordered) }
    LaunchedEffect(ordered, shown, scroll.isScrollInProgress) {
        if (shown == null && !scroll.isScrollInProgress) stable = ordered
    }
    val visible = stable
    if (visible.isEmpty()) Text("No apps connected yet. Set them up in Cuebot on your computer.")
    Row(verticalAlignment = Alignment.CenterVertically) {
        Row(Modifier.weight(1f).horizontalScroll(scroll), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            visible.forEach { item ->
                Row(
                    Modifier.heightIn(min = 48.dp).clip(CircleShape).background(colors.card, CircleShape).border(0.5.dp, colors.line, CircleShape).clickable { shown = item }
                        .padding(horizontal = 10.dp, vertical = 6.dp)
                        .semantics(mergeDescendants = true) { contentDescription = "${item.name}, ${item.state.label}" },
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Box(Modifier.size(9.dp).background(stateColor(item.state), CircleShape))
                    Spacer(Modifier.width(6.dp))
                    val label = if (item.state == ConnectionState.Error || item.state == ConnectionState.Disconnected)
                        "${item.name} · ${item.state.label}" else item.name
                    Text(label, style = MaterialTheme.typography.labelMedium)
                }
            }
            if (hidden > 0) TextButton(onClick = { all = !all }) { Text(if (all) "Show fewer" else "Show all ($hidden)") }
        }
        if (scroll.canScrollForward) Text("›")
    }
    shown?.let { item ->
        AlertDialog(
            onDismissRequest = { shown = null },
            title = { Text(item.name) },
            text = { Text(if (item.status.isEmpty()) item.state.label else "${item.state.label}: ${item.status}") },
            confirmButton = { TextButton(onClick = { shown = null }) { Text("OK") } },
        )
    }
}

@Composable
private fun stateColor(state: ConnectionState): Color {
    val c = LocalCuebotColors.current
    return when (state) {
        ConnectionState.Connected -> c.good
        ConnectionState.Connecting -> c.warn
        ConnectionState.Error -> c.bad
        else -> c.muted
    }
}

// Subathon

private enum class TimerAsk { Minutes, Multiplier }

@Composable
private fun SubathonCard(vm: DashboardViewModel, timer: SubathonTimer) {
    val colors = LocalCuebotColors.current
    var asking by remember { mutableStateOf<TimerAsk?>(null) }
    var menu by remember { mutableStateOf(false) }
    // Counted down here from endsAt: no update from Cuebot is needed every second.
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(timer) {
        while (true) {
            now = System.currentTimeMillis()
            delay(1_000 - now % 1_000)
        }
    }
    Card(timer.name.ifEmpty { "Subathon" }, Icons.Filled.Timer, Modifier.testTag("subathon-${timer.id}")) {
        val board by vm.state.collectAsStateWithLifecycle()
        if (board.controlTarget == "timer-${timer.id}") board.controlError?.let { Text(it, color = colors.bad) }
        Text(
            SubathonTimer.format(timer.remainingAt(now)),
            fontSize = 44.sp, fontWeight = FontWeight.Bold, fontFamily = FontFamily.Monospace,
            textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth().testTag("subathon-time")
                .semantics { contentDescription = "Time left ${SubathonTimer.format(timer.remainingAt(now))}" },
        )
        Row(verticalAlignment = Alignment.CenterVertically) {
            val stateColor = when (timer.state) {
                SubathonTimer.State.Running -> colors.good
                SubathonTimer.State.Paused -> colors.warn
                else -> colors.muted
            }
            Text(timer.state.name, color = stateColor, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold,
                modifier = Modifier.background(stateColor.copy(alpha = 0.2f), CircleShape).padding(horizontal = 8.dp, vertical = 3.dp))
            Spacer(Modifier.weight(1f))
            Text("Added ${SubathonTimer.format(timer.added)}", color = colors.muted, style = MaterialTheme.typography.labelSmall)
            Spacer(Modifier.width(8.dp))
            Text(multiplierText(timer.multiplier), color = colors.muted, style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
        }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            when (timer.state) {
                SubathonTimer.State.Running -> ControlButton("Pause", Icons.Filled.Pause) { vm.subathon(timer, CuebotClient.SubathonCommand.pause) }
                SubathonTimer.State.Paused -> ControlButton("Resume", Icons.Filled.PlayArrow) { vm.subathon(timer, CuebotClient.SubathonCommand.resume) }
                else -> ControlButton("Start", Icons.Filled.PlayArrow) { vm.subathon(timer, CuebotClient.SubathonCommand.start) }
            }
            Spacer(Modifier.weight(1f))
            OutlinedButton(onClick = { vm.addTime(timer, 60.0) }, contentPadding = PaddingValues(horizontal = 10.dp)) { Text("+1 min") }
            OutlinedButton(onClick = { vm.addTime(timer, 300.0) }, contentPadding = PaddingValues(horizontal = 10.dp), modifier = Modifier.testTag("add-5-min")) { Text("+5 min") }
            Box {
                IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, contentDescription = "More timer controls") }
                DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                    DropdownMenuItem(text = { Text("Add or remove minutes…") }, onClick = { menu = false; asking = TimerAsk.Minutes })
                    HorizontalDivider()
                    listOf(0.5, 1.0, 2.0).forEach { v ->
                        DropdownMenuItem(text = { Text(multiplierText(v)) }, onClick = { menu = false; vm.setMultiplier(timer, v) })
                    }
                    DropdownMenuItem(text = { Text("Other multiplier…") }, onClick = { menu = false; asking = TimerAsk.Multiplier })
                }
            }
        }
    }
    when (asking) {
        TimerAsk.Minutes -> NumberPrompt("Add time", "Minutes to add (negative takes time off).", "10", { asking = null }) { vm.addTime(timer, it * 60) }
        TimerAsk.Multiplier -> NumberPrompt("Set multiplier", "How much each event adds, e.g. 1.5.", "1.5", { asking = null }) { if (it > 0) vm.setMultiplier(timer, it) }
        null -> {}
    }
}

@Composable
private fun ControlButton(label: String, icon: ImageVector, onClick: () -> Unit) {
    Button(onClick = onClick, contentPadding = PaddingValues(horizontal = 12.dp)) {
        Icon(icon, contentDescription = null, modifier = Modifier.size(18.dp))
        Spacer(Modifier.width(4.dp))
        Text(label)
    }
}

private val numberFormat = DecimalFormat("#,##0.##")
fun multiplierText(value: Double): String = numberFormat.format(value) + "×"
fun points(value: Double): String = numberFormat.format(value)

// Goals

private enum class GoalAsk { Add, Set, Multiplier }

@Composable
private fun GoalCard(vm: DashboardViewModel, goal: PointsGoal) {
    val colors = LocalCuebotColors.current
    var asking by remember { mutableStateOf<GoalAsk?>(null) }
    var menu by remember { mutableStateOf(false) }
    var confirmReset by remember { mutableStateOf(false) }
    Card(goal.name.ifEmpty { "Goal" }, Icons.Filled.Flag, Modifier.testTag("goal-${goal.id}")) {
        val board by vm.state.collectAsStateWithLifecycle()
        if (board.controlTarget == "goal-${goal.id}") board.controlError?.let { Text(it, color = colors.bad) }
        Row(verticalAlignment = Alignment.Bottom) {
            Text(points(goal.points), fontSize = 34.sp, fontWeight = FontWeight.Bold, fontFamily = FontFamily.Monospace, modifier = Modifier.testTag("goal-points"))
            Spacer(Modifier.width(6.dp))
            Text("points", color = colors.muted, modifier = Modifier.padding(bottom = 6.dp))
            Spacer(Modifier.weight(1f))
            if (goal.multiplier != 1.0) Text(multiplierText(goal.multiplier), color = colors.muted, style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
        }
        LinearProgressIndicator(progress = { goal.progressToNext.toFloat() }, modifier = Modifier.fillMaxWidth(), trackColor = colors.raised)
        val next = goal.next
        if (next != null) Text("Next: ${next.name} at ${points(next.points)}", style = MaterialTheme.typography.bodyMedium)
        else if (goal.steps.isNotEmpty()) Text("Every step reached", color = colors.good, style = MaterialTheme.typography.bodyMedium)
        if (goal.steps.isNotEmpty()) {
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                goal.steps.forEach { step ->
                    val reached = step.reached || goal.points >= step.points
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Icon(if (reached) Icons.Filled.CheckCircle else Icons.Filled.RadioButtonUnchecked, contentDescription = if (reached) "Reached" else null,
                            tint = if (reached) colors.good else colors.muted, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("${step.name} · ${points(step.points)}", style = MaterialTheme.typography.bodySmall)
                    }
                }
            }
        }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf(1.0, 5.0, 10.0).forEach { n ->
                OutlinedButton(onClick = { vm.addPoints(goal, n) }, contentPadding = PaddingValues(horizontal = 10.dp), modifier = Modifier.testTag("goal-add-${n.toInt()}")) { Text("+${n.toInt()}") }
            }
            Spacer(Modifier.weight(1f))
            Box {
                IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, contentDescription = "More goal controls") }
                DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                    DropdownMenuItem(text = { Text("Add points…") }, onClick = { menu = false; asking = GoalAsk.Add })
                    DropdownMenuItem(text = { Text("Set points…") }, onClick = { menu = false; asking = GoalAsk.Set })
                    DropdownMenuItem(text = { Text("Multiplier…") }, onClick = { menu = false; asking = GoalAsk.Multiplier })
                    HorizontalDivider()
                    DropdownMenuItem(text = { Text("Reset", color = colors.bad) }, onClick = { menu = false; confirmReset = true })
                }
            }
        }
    }
    when (asking) {
        GoalAsk.Add -> NumberPrompt("Add points", "Negative takes points off.", "25", { asking = null }) { vm.addPoints(goal, it) }
        GoalAsk.Set -> NumberPrompt("Set points", "The goal's new total.", "100", { asking = null }) { vm.setPoints(goal, it) }
        GoalAsk.Multiplier -> NumberPrompt("Set multiplier", "How much each event counts, e.g. 2.", "2", { asking = null }) { if (it > 0) vm.setMultiplier(goal, it) }
        null -> {}
    }
    if (confirmReset) {
        AlertDialog(
            onDismissRequest = { confirmReset = false },
            title = { Text("Reset ${goal.name}?") },
            text = { Text("This sets points to 0 and starts the steps over.") },
            confirmButton = { TextButton(onClick = { if (confirmReset) { confirmReset = false; vm.reset(goal) } }) { Text("Reset to 0", color = colors.bad) } },
            dismissButton = { TextButton(onClick = { confirmReset = false }) { Text("Cancel") } },
        )
    }
}

// Top spenders

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun TopSpendersCard(vm: DashboardViewModel, state: DashboardViewModel.UiState, spenders: TopSpenders) {
    val colors = LocalCuebotColors.current
    var period by rememberSaveable { mutableStateOf("stream") }
    var platform by rememberSaveable { mutableStateOf("all") }
    val periods = spenders.periodKeys
    val current = if (period in periods) period else periods.firstOrNull() ?: "stream"
    val picked = state.picked
    var choosing by rememberSaveable { mutableStateOf<DateChoice?>(null) }
    val platforms = if (picked == null) spenders.platformKeys(current) else TopSpenders.platformOrder(picked.boards?.keys ?: emptySet())
    val shownPlatform = if (platform in platforms) platform else "all"
    val board = if (picked == null) spenders.board(current, shownPlatform) else picked.boards?.let { it[shownPlatform] ?: SpenderBoard() }
    Card("Top spenders", Icons.Filled.EmojiEvents, Modifier.testTag("top-spenders")) {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            periods.forEach { key ->
                FilterChip(selected = picked == null && key == current, onClick = { period = key; vm.pickDays(null) }, label = { Text(periodName(key)) })
            }
            if (spenders.canPickDays) DateChoice.entries.forEach { choice ->
                FilterChip(selected = picked != null && DateChoice.of(picked.days) == choice, onClick = { choosing = choice }, label = { Text(choice.title) },
                    modifier = Modifier.testTag("spenders-${choice.name}"))
            }
        }
        if (picked != null) TextButton(onClick = { choosing = DateChoice.of(picked.days) }, modifier = Modifier.testTag("spenders-dates")) {
            Icon(Icons.Filled.CalendarMonth, contentDescription = "Change dates", modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Text(picked.days.text())
        }
        if (platforms.size > 1) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                platforms.forEach { key ->
                    FilterChip(selected = key == shownPlatform, onClick = { platform = key },
                        label = { Text(if (key == "all") "All platforms" else if (key.equals("youtube", true)) "YouTube" else key.replaceFirstChar { it.uppercase() }) })
                }
            }
        }
        if (board == null) {
            if (picked!!.failed) SpendersFailed("Couldn't load these dates.") { vm.pickDays(picked.days) }
            else Row(Modifier.semantics(mergeDescendants = true) { liveRegion = LiveRegionMode.Polite }, verticalAlignment = Alignment.CenterVertically) {
                CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                Spacer(Modifier.width(10.dp))
                Text("Loading spenders…", color = colors.muted)
            }
        } else if (board.spenders.isEmpty()) {
            Text(if (picked == null) "No spenders for this period." else "No spenders for these dates.", color = colors.muted, modifier = Modifier.testTag("spenders-empty"))
        } else {
            board.spenders.take(5).forEach { s ->
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.semantics(mergeDescendants = true) {}) {
                    Text("${s.rank}", fontWeight = FontWeight.Bold, modifier = Modifier.width(24.dp))
                    PlatformIcon(s.platform)
                    Spacer(Modifier.width(8.dp))
                    Text(s.name, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                    Text(s.formatted, fontWeight = FontWeight.SemiBold, fontFamily = FontFamily.Monospace)
                }
            }
        }
        if (!board?.formattedTotal.isNullOrEmpty()) Text("Total ${board.formattedTotal}", color = colors.muted, style = MaterialTheme.typography.labelSmall)
        if (board != null && picked?.failed == true) SpendersFailed("Couldn't refresh.") { vm.pickDays(picked.days) }
    }
    choosing?.let { choice ->
        SpenderDaysPicker(choice, if (choice == DateChoice.Since) state.lastSince else state.lastRange, onCancel = { choosing = null }) { days ->
            choosing = null
            vm.pickDays(days)
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SpendersFailed(text: String, retry: () -> Unit) {
    FlowRow(verticalArrangement = Arrangement.Center, itemVerticalAlignment = Alignment.CenterVertically) {
        Text(text, color = LocalCuebotColors.current.bad, modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite })
        TextButton(onClick = retry) { Text("Try again") }
    }
}

private fun periodName(key: String) = when (key) {
    "stream" -> "Stream"
    "day" -> "Day"
    "week" -> "Week"
    "month" -> "Month"
    "year" -> "Year"
    "alltime", "all" -> "All time"
    else -> key.replaceFirstChar { it.uppercase() }
}

// Totals

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun TotalsCard(totals: Map<String, JsonElement>) {
    val colors = LocalCuebotColors.current
    val rows = StreamTotals.rows(totals)
    if (rows.isEmpty()) {
        Text("This stream · Nothing counted yet", modifier = Modifier.testTag("totals"))
        return
    }
    Card("This stream", Icons.Filled.BarChart, Modifier.testTag("totals")) {
        Column {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                rows.forEach { row ->
                    Column(Modifier.widthIn(min = 100.dp).semantics(mergeDescendants = true) {}) {
                        Text(row.value, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
                        Text(row.label, style = MaterialTheme.typography.labelMedium)
                        if (row.detail.isNotEmpty()) Text(row.detail, color = colors.muted, style = MaterialTheme.typography.labelSmall, modifier = Modifier.testTag("total-detail-${row.type}"))
                    }
                }
            }
        }
    }
}

// Feed

@Composable
private fun FeedCard(feed: List<FeedItem>) {
    val colors = LocalCuebotColors.current
    if (feed.isEmpty()) {
        Text("Activity · No events yet", modifier = Modifier.testTag("feed"))
        return
    }
    Card("Activity", Icons.AutoMirrored.Filled.List, Modifier.testTag("feed")) {
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            feed.take(50).forEach { item ->
                Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}, verticalAlignment = Alignment.Top) {
                    PlatformIcon(item.platform)
                    Spacer(Modifier.width(10.dp))
                    Column(Modifier.weight(1f)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(item.title.ifEmpty { "${item.user} · ${item.kind}" }, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold,
                                maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false))
                            if (item.isTest) {
                                Spacer(Modifier.width(6.dp))
                                Text("TEST", color = colors.warn, fontSize = 10.sp, fontWeight = FontWeight.Bold,
                                    modifier = Modifier.background(colors.warn.copy(alpha = 0.22f), CircleShape).padding(horizontal = 5.dp, vertical = 1.dp).testTag("test-badge"))
                            }
                        }
                        if (item.detail.isNotEmpty()) Text(item.detail, color = colors.muted, style = MaterialTheme.typography.bodySmall, maxLines = 3, overflow = TextOverflow.Ellipsis)
                    }
                    Spacer(Modifier.width(4.dp))
                    Column(horizontalAlignment = Alignment.End) {
                        if (item.amount.isNotEmpty()) Text(item.amount, style = MaterialTheme.typography.bodySmall, fontWeight = FontWeight.SemiBold)
                        relativeTime(item.time)?.let { Text(it, color = colors.muted, style = MaterialTheme.typography.labelSmall) }
                    }
                }
                HorizontalDivider(color = colors.line)
            }
        }
    }
}

internal fun relativeTime(text: String): String? = runCatching {
    val millis = OffsetDateTime.parse(text).toInstant().toEpochMilli()
    val now = System.currentTimeMillis()
    // The computer's clock can run a little ahead of the phone's: never "In 2 seconds".
    if (now - millis < 5_000) "Just now" else DateUtils.getRelativeTimeSpanString(millis, now, DateUtils.SECOND_IN_MILLIS).toString()
}.getOrNull()

/** A small round badge in the platform's colour with its initial ($ for donation services, a dot for none). */
@Composable
fun PlatformIcon(platform: String) {
    val colors = LocalCuebotColors.current
    val known = platform.lowercase() in setOf("twitch", "youtube", "kick", "rumble")
    val color = when {
        platform.isEmpty() -> colors.muted
        known -> colors.platform(platform)
        else -> MaterialTheme.colorScheme.primary
    }
    Box(
        Modifier.size(22.dp).background(color, CircleShape).semantics { contentDescription = platform },
        contentAlignment = Alignment.Center,
    ) {
        val letter = when {
            platform.isEmpty() -> ""
            known -> platform.take(1).uppercase()
            else -> "$"
        }
        Text(letter, color = if (platform.lowercase() == "kick") Color.Black else Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold)
    }
}

// Quick actions

@Composable
private fun QuickActionsCard(vm: DashboardViewModel, state: DashboardViewModel.UiState, width: Int, edit: () -> Unit) {
    val colors = LocalCuebotColors.current
    val scope = rememberCoroutineScope()
    val haptics = LocalHapticFeedback.current
    var confirming by remember { mutableStateOf<DashboardViewModel.Pinned?>(null) }
    var result by remember { mutableStateOf<Pair<String, DashboardViewModel.RunResult>?>(null) }
    fun run(p: DashboardViewModel.Pinned) {
        scope.launch {
            val outcome = vm.run(p)
            result = p.id to outcome
            haptics.performHapticFeedback(if (outcome is DashboardViewModel.RunResult.Failed) HapticFeedbackType.Reject else HapticFeedbackType.Confirm)
            delay(1_500)
            if (result?.first == p.id && outcome == DashboardViewModel.RunResult.Started) result = null
        }
    }
    if (state.pinned.isEmpty()) {
        TextButton(onClick = edit, modifier = Modifier.fillMaxWidth().testTag("quick-actions")) { Text("Pin quick actions") }
        return
    }
    Card("Quick actions", Icons.Filled.Bolt, Modifier.testTag("quick-actions"), edit) {
        BoxWithConstraints {
            val count = actionColumns(width, maxWidth.value.toInt())
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                state.pinned.chunked(count).forEach { pair ->
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        pair.forEach { p ->
                            val tint = when (result?.takeIf { it.first == p.id }?.second) {
                                null -> MaterialTheme.colorScheme.primary
                                is DashboardViewModel.RunResult.Failed -> colors.bad
                                DashboardViewModel.RunResult.Started -> colors.good
                            }
                            Button(
                                onClick = { if (p.askFirst) confirming = p else run(p) },
                                colors = ButtonDefaults.buttonColors(containerColor = tint),
                                shape = RoundedCornerShape(10.dp),
                                modifier = Modifier.weight(1f).heightIn(min = 48.dp).testTag("quick-action-${p.id}"),
                            ) {
                                if (p.askFirst) Icon(Icons.Filled.Shield, "Asks first", modifier = Modifier.size(18.dp))
                                Text(p.name, textAlign = TextAlign.Center, fontWeight = FontWeight.SemiBold)
                            }
                        }
                        repeat(count - pair.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
        }
        if (result?.second == DashboardViewModel.RunResult.Started) {
            state.pinned.firstOrNull { it.id == result?.first }?.let { Text("Started ${it.name}", Modifier.semantics { liveRegion = LiveRegionMode.Polite }) }
        }
        (result?.second as? DashboardViewModel.RunResult.Failed)?.let { Text(it.message, color = colors.bad, style = MaterialTheme.typography.bodySmall) }
    }
    confirming?.let { p ->
        AlertDialog(
            onDismissRequest = { confirming = null },
            title = { Text("Run ${p.name}?") },
            confirmButton = { TextButton(onClick = { if (confirming == p) { confirming = null; run(p) } }) { Text("Run") } },
            dismissButton = { TextButton(onClick = { confirming = null }) { Text("Cancel") } },
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun QuickActionsEditor(vm: DashboardViewModel, state: DashboardViewModel.UiState, close: () -> Unit) {
    val colors = LocalCuebotColors.current
    LaunchedEffect(Unit) { vm.fetchActions() }
    var query by rememberSaveable { mutableStateOf("") }
    val enabled = state.available.filter { it.enabled }
    val search = enabled.size > 20
    val matches = matchingActions(enabled, if (search) query else "")
    ModalBottomSheet(onDismissRequest = close, sheetMaxWidth = 600.dp,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = colors.ground, contentColor = colors.text) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Quick actions", style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f).padding(horizontal = 16.dp))
            TextButton(onClick = close) { Text("Done") }
        }
        LazyColumn(Modifier.fillMaxWidth().testTag("quick-actions-editor")) {
            if (state.pinned.isNotEmpty()) {
                item { SectionHeader("Pinned") }
                items(state.pinned, key = { "p-" + it.id }) { p ->
                    ListItem(
                        headlineContent = { Text(p.name) },
                        supportingContent = {
                            FlowRow {
                                IconButton(onClick = { vm.move(p.id, -1) }) { Icon(Icons.Filled.ArrowUpward, contentDescription = "Move up") }
                                IconButton(onClick = { vm.move(p.id, 1) }) { Icon(Icons.Filled.ArrowDownward, contentDescription = "Move down") }
                                TextButton(onClick = { vm.unpin(p.id) }) { Text("Unpin") }
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Text("Ask before running", Modifier.weight(1f))
                                    Switch(checked = p.askFirst, onCheckedChange = { vm.setAskFirst(p.id, it) },
                                        modifier = Modifier.semantics { contentDescription = "Ask before running ${p.name}" })
                                }
                            }
                        },
                        colors = ListItemDefaults.colors(containerColor = colors.card),
                    )
                }
                item { Text("Turn this on for actions like ending a stream.", color = colors.muted, modifier = Modifier.padding(16.dp)) }
            }
            if (search) item {
                OutlinedTextField(query, { query = it }, label = { Text("Find an action") }, singleLine = true,
                    modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp))
                if (query.isNotEmpty()) TextButton(onClick = { query = "" }) { Text("Clear search") }
            }
            item { SectionHeader("All actions") }
            when {
                state.actionsLoading -> item { Text("Loading actions…") }
                state.actionsError != null -> item {
                    Text(state.actionsError, color = colors.bad, modifier = Modifier.padding(16.dp))
                    TextButton(onClick = vm::fetchActions) { Text("Retry") }
                }
                enabled.isEmpty() -> item { Text("No enabled actions. On your computer, open Automation › Actions.") }
                matches.isEmpty() -> item { Text("No matching actions") }
            }
            items(matches, key = { "a-" + it.id }) { action ->
                val pinned = state.pinned.any { it.id == action.id }
                ListItem(
                    headlineContent = { Text(action.name) },
                    supportingContent = if (action.group.isNotEmpty()) ({ Text(action.group, color = colors.muted) }) else null,
                    trailingContent = { Text(if (pinned) "Unpin" else "Pin", color = MaterialTheme.colorScheme.primary) },
                    colors = ListItemDefaults.colors(containerColor = colors.card),
                    modifier = Modifier.clickable { vm.toggle(action) }.testTag("action-${action.id}"),
                )
            }
            item { Spacer(Modifier.size(32.dp)) }
        }
    }
}

@Composable
private fun SectionHeader(text: String) {
    Text(text.uppercase(), color = LocalCuebotColors.current.muted, style = MaterialTheme.typography.labelMedium, modifier = Modifier.padding(start = 16.dp, top = 16.dp, bottom = 6.dp))
}

/** A dialog asking for one number. */
@Composable
fun NumberPrompt(title: String, message: String, placeholder: String, dismiss: () -> Unit, done: (Double) -> Unit) {
    var text by rememberSaveable { mutableStateOf("") }
    var invalid by rememberSaveable { mutableStateOf(false) }
    var submitted by remember { mutableStateOf(false) }
    val multiplier = title == "Set multiplier"
    val focus = remember { FocusRequester() }
    AlertDialog(
        onDismissRequest = dismiss,
        title = { Text(title) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Text(message)
                Spacer(Modifier.size(8.dp))
                OutlinedTextField(text, { text = it; invalid = false }, isError = invalid, placeholder = { Text(placeholder) }, singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal), modifier = Modifier.focusRequester(focus).testTag("number-field"))
                if (invalid) Text(if (multiplier) "Enter a multiplier greater than 0." else "Enter a number.", color = MaterialTheme.colorScheme.error)
                if (!multiplier) TextButton(onClick = {
                    text = if (text.startsWith("-")) text.drop(1) else "-$text"
                }, modifier = Modifier.semantics { contentDescription = "Change sign" }) { Text("±") }
            }
        },
        confirmButton = {
            TextButton(onClick = {
                val number = numberInput(text, multiplier)
                if (number == null || title == "Add time" && !(number * 60).isFinite()) {
                    invalid = true
                    focus.requestFocus()
                } else if (!submitted) {
                    submitted = true
                    done(number)
                    dismiss()
                }
            }, modifier = Modifier.testTag("number-ok")) { Text(title) }
        },
        dismissButton = { TextButton(onClick = dismiss) { Text("Cancel") } },
    )
}
