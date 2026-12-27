package digital.techdaddy.cuebot.companion.ui.chat

import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.ui.layout.Layout
import digital.techdaddy.cuebot.companion.ui.shortWindow
import digital.techdaddy.cuebot.core.StreamState
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.horizontalScroll
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.ui.text.input.ImeAction
import digital.techdaddy.cuebot.companion.ui.dashboard.DashboardViewModel
import androidx.compose.material.icons.filled.Close
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Send
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.foundation.interaction.DragInteraction
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.snapshotFlow
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import digital.techdaddy.cuebot.companion.AppContainer
import digital.techdaddy.cuebot.companion.ui.ConnectionGate
import digital.techdaddy.cuebot.companion.ui.LocalOpenMenu
import digital.techdaddy.cuebot.companion.ui.MenuButton
import digital.techdaddy.cuebot.companion.ui.ReconnectingBar
import digital.techdaddy.cuebot.companion.ui.Unavailable
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.core.ChatLine
import digital.techdaddy.cuebot.core.EventsCardSettings
import digital.techdaddy.cuebot.core.ModAction
import digital.techdaddy.cuebot.core.PlatformCapabilities
import digital.techdaddy.cuebot.core.SendAs
import digital.techdaddy.cuebot.core.ToolCapability
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ChatScreen(vm: ChatViewModel, container: AppContainer, board: DashboardViewModel.UiState, goToSettings: () -> Unit) {
    val state by vm.state.collectAsStateWithLifecycle()
    val values by container.store.values.collectAsStateWithLifecycle()
    val card = EventsCardSettings.from(values)
    val density = LocalDensity.current
    val keyboard = WindowInsets.ime.getBottom(density) > 0
    val constrained = keyboard && shortWindow()
    var sheet by rememberSaveable { mutableStateOf(false) }
    var acting by remember { mutableStateOf<ChatLine?>(null) }
    val dismissHint = { container.store.put("chat.moderationHintDismissed", "true") }
    Column(Modifier.fillMaxSize().imePadding()) {
        if (!constrained) Row(Modifier.fillMaxWidth().statusBarsPadding().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
            MenuButton()
            Text("Chat", style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(start = if (LocalOpenMenu.current == null) 16.dp else 8.dp, end = 8.dp))
            if (!keyboard && state.rows.isNotEmpty() && values["chat.moderationHintDismissed"] != "true") {
                Text("Tap a message to moderate", style = MaterialTheme.typography.labelMedium, modifier = Modifier.weight(1f, fill = false))
                IconButton(onClick = dismissHint) { Icon(Icons.Filled.Close, "Dismiss hint") }
            }
        }
        ConnectionGate(container, goToSettings) {
            if (state.tooOld) {
                Unavailable(Icons.Filled.SystemUpdate, "Update Cuebot", "Update Cuebot on your computer to use Chat.")
                return@ConnectionGate
            }
            BoxWithConstraints(Modifier.fillMaxSize().then(if (constrained) Modifier.statusBarsPadding() else Modifier)) {
                val shown = card.filter(board.dashboard?.feed.orEmpty())
                val settings = goToSettings.takeIf { card.groups.isEmpty() }
                val empty = when {
                    settings != null -> "No event types selected"
                    board.tooOld || board.error != null -> "Events unavailable"
                    board.dashboard == null -> "Loading events…"
                    else -> "No events yet"
                }
                val layout = eventLayout(maxWidth.value, maxHeight.value, density.fontScale, keyboard)
                val panel = card.visible && layout.panel
                val compact = layout.compact
                val limit = layout.listHeight.dp
                val filters = state.filters(board.dashboard?.connections.orEmpty())
                // A low, wide window (a phone held sideways) opens the events next to the messages, so chat stays in view.
                val beside = compact && !keyboard && !panel && maxWidth >= 520.dp
                val strip: @Composable () -> Unit = {
                    if (card.visible && !panel) EventsStrip(shown, card.expanded && (beside || !compact), limit, empty, settings, list = !beside) {
                        if (compact && !beside) sheet = true
                        else container.store.put(EventsCardSettings.EXPANDED_KEY, (!card.expanded).toString())
                    }
                }
                val sharedRow = compact && maxWidth >= 520.dp && card.visible && !panel
                Row(Modifier.fillMaxSize()) {
                    Column(Modifier.weight(1f)) {
                        // Keep input reachable even when the keyboard leaves only a couple of rows.
                        Column(Modifier.weight(1f)) {
                            if (state.isReconnecting) ReconnectingBar((state.streamState as? StreamState.Reconnecting)?.busy == true)
                            if (constrained) {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    MenuButton()
                                    Box(Modifier.weight(1f)) { strip() }
                                    Box(Modifier.weight(1f)) { PlatformFilter(filters, state, vm::showPlatform) }
                                }
                            } else if (sharedRow) {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Box(Modifier.weight(1f)) { strip() }
                                    Box(Modifier.weight(1f)) { PlatformFilter(filters, state, vm::showPlatform) }
                                }
                            } else {
                                strip()
                                if (!keyboard || this@BoxWithConstraints.maxHeight >= 420.dp) PlatformFilter(filters, state, vm::showPlatform)
                            }
                            if (!state.loaded) Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) { CircularProgressIndicator() }
                            else if (state.error != null && state.rows.isEmpty()) {
                                Column(Modifier.weight(1f).verticalScroll(rememberScrollState())) {
                                    Text(state.error.orEmpty())
                                    TextButton(onClick = vm::retry) { Text("Retry") }
                                }
                            } else {
                                Row(Modifier.weight(1f)) {
                                    Messages(state, Modifier.weight(1f), { vm.showPlatform(null) }) { dismissHint(); acting = it }
                                    if (beside && card.visible && card.expanded)
                                        EventList(shown, Modifier.width(240.dp).fillMaxHeight().padding(horizontal = 8.dp), empty, settings)
                                }
                                if (state.error != null) TextButton(onClick = vm::retry) { Text("${state.error} · Retry") }
                            }
                            OutcomeLine(state.outcome, vm::dismissOutcome)
                        }
                        HorizontalDivider(color = LocalCuebotColors.current.line)
                        SendBox(vm, state, compact)
                    }
                    if (panel) EventsPanel(shown, empty, settings)
                }
                if (sheet && card.visible) ModalBottomSheet(onDismissRequest = { sheet = false },
                    sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
                    Text("Events", style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(horizontal = 12.dp))
                    EventList(shown, Modifier.fillMaxWidth().padding(12.dp), empty, settings)
                }
            }
        }
    }
    acting?.let { line -> ModerationDialog(line, state.capabilities(line.platform), vm, onClose = { acting = null }) }
}

@Composable
private fun PlatformFilter(platforms: List<String>, state: ChatViewModel.UiState, choose: (String?) -> Unit) {
    if (platforms.size < 2 && state.filter == null) return
    val list = rememberLazyListState()
    LaunchedEffect(state.filter) { list.scrollToItem(0) }
    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Text("Show ", style = MaterialTheme.typography.labelMedium)
        LazyRow(Modifier.weight(1f), state = list, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            item {
                FilterChip(selected = state.filter == null, onClick = { choose(null) }, label = { Text("All") }, modifier = Modifier.testTag("chat-filter-all"))
            }
            items(platforms, key = { it }) { p ->
                FilterChip(selected = state.filter == p, onClick = { choose(p) }, label = { Text(p) }, modifier = Modifier.testTag("chat-filter-$p"))
            }
        }
        if (list.canScrollForward) Text("›")
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun Messages(state: ChatViewModel.UiState, modifier: Modifier, showAll: () -> Unit, onAct: (ChatLine) -> Unit) {
    val colors = LocalCuebotColors.current
    val rows = state.visibleRows
    val list = rememberLazyListState()
    // Follow new lines while the list is at (or near) the bottom. Whether it follows is decided by the reader's own
    // scrolling, not by what is on screen, so a list that is laid out afresh (turning the device, the events card
    // moving between beside and above chat) opens at the newest line instead of the oldest.
    var follow by rememberSaveable(state.filter) { mutableStateOf(true) }
    var dragged by remember { mutableStateOf(false) }
    LaunchedEffect(state.filter) { if (follow && rows.isNotEmpty()) list.requestScrollToItem(rows.lastIndex) }
    LaunchedEffect(list) {
        list.interactionSource.interactions.collect { if (it is DragInteraction.Start) { dragged = true; follow = false } }
    }
    LaunchedEffect(list, state.filter) {
        // When a scroll the reader started comes to rest: follow again only if they left it at the bottom.
        snapshotFlow { list.isScrollInProgress }.collect { scrolling ->
            if (!scrolling && dragged) {
                dragged = false
                follow = !list.canScrollForward
            }
        }
    }
    val count by rememberUpdatedState(rows.size)
    val newest by rememberUpdatedState(rows.lastOrNull()?.key)
    LaunchedEffect(list, state.filter) {
        // New lines, or a new height (turning the device, the keyboard): stay on the newest line while following.
        // requestScrollToItem, not scrollToItem: the viewport height changes during layout, and this can run before
        // that layout pass ends; scrollToItem forces a remeasure then and Compose throws ("performMeasureAndLayout
        // called during measure layout"). The request is applied on the next measure instead.
        snapshotFlow { Triple(count, list.layoutInfo.viewportSize.height, newest) }.collect { (n, _, _) -> if (n > 0 && follow) list.requestScrollToItem(n - 1) }
    }
    if (state.loaded && rows.isEmpty()) {
        Box(modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text(state.filter?.let { "No messages from $it yet." } ?: "No chat yet. New messages will appear here.",
                    color = colors.muted, modifier = Modifier.padding(12.dp).testTag("chat-empty"))
                if (state.filter != null) TextButton(onClick = showAll) { Text("Show all") }
            }
        }
        return
    }
    LazyColumn(modifier.fillMaxWidth().testTag("chat-list"), state = list, verticalArrangement = Arrangement.spacedBy(2.dp)) {
        items(rows, key = { it.key }) { row ->
            when (row) {
                is ChatViewModel.Row.Notice -> Text(
                    row.text, color = colors.muted, fontStyle = FontStyle.Italic, style = MaterialTheme.typography.bodySmall,
                    modifier = Modifier.padding(horizontal = 12.dp, vertical = 2.dp),
                )
                is ChatViewModel.Row.Message -> {
                    val line = row.line
                    // Chat is shown as plain text only: no links, markup or images from viewers.
                    val text = buildAnnotatedString {
                        withStyle(SpanStyle(color = colors.platform(line.platform), fontWeight = FontWeight.Bold)) { append(line.platform.take(2).uppercase()) }
                        append("  ")
                        withStyle(SpanStyle(fontWeight = FontWeight.Bold)) { append(line.user) }
                        append(": ")
                        withStyle(SpanStyle(textDecoration = if (line.deleted) TextDecoration.LineThrough else null, color = if (line.deleted) colors.muted else colors.text)) {
                            append(line.text)
                        }
                        if (line.deleted) withStyle(SpanStyle(color = colors.muted, fontStyle = FontStyle.Italic)) { append("  (deleted)") }
                    }
                    Text(
                        text,
                        style = MaterialTheme.typography.bodyMedium,
                        modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)
                            .combinedClickable(onClick = { onAct(line) }, onLongClick = { onAct(line) }, onClickLabel = "Moderate")
                            .padding(horizontal = 12.dp, vertical = 4.dp)
                            .testTag("chat-line-${line.id}"),
                    )
                }
            }
        }
    }
    if (!follow && list.canScrollForward) TextButton(onClick = {
        follow = true
        list.requestScrollToItem(rows.lastIndex)
    }) { Text("Jump to latest") }
}

@Composable
private fun OutcomeLine(outcome: ChatViewModel.Outcome?, dismiss: () -> Unit) {
    if (outcome == null) return
    val colors = LocalCuebotColors.current
    val uri = LocalUriHandler.current
    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(outcome.text, color = if (outcome.ok) colors.good else colors.warn, style = MaterialTheme.typography.bodySmall,
            modifier = Modifier.weight(1f).testTag("chat-outcome").semantics { liveRegion = LiveRegionMode.Polite })
        if (outcome.websiteUrl.startsWith("https://")) TextButton(onClick = { runCatching { uri.openUri(outcome.websiteUrl) } }) { Text("On the website") }
        TextButton(onClick = dismiss) { Text("OK") }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun SendBox(vm: ChatViewModel, state: ChatViewModel.UiState, compact: Boolean) {
    var picking by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    val enabled = state.draft.isNotBlank() && state.canSubmit
    fun submit() {
        if (enabled) scope.launch { vm.send(state.draft) }
    }
    val target: @Composable (Boolean) -> Unit = { brief ->
        Box {
            TextButton(onClick = { picking = true }, contentPadding = androidx.compose.foundation.layout.PaddingValues(4.dp),
                modifier = Modifier.testTag("chat-send-to")) {
                Text(if (state.sendTo != ChatViewModel.ALL) "To: ${state.sendTo}" else if (brief) "To: All" else "To: All platforms",
                    maxLines = 1, softWrap = false)
                Icon(Icons.Filled.ArrowDropDown, contentDescription = "Choose where to send")
            }
            DropdownMenu(expanded = picking, onDismissRequest = { picking = false }) {
                state.sendTargets.forEach { p ->
                    DropdownMenuItem(text = { Text(if (p == ChatViewModel.ALL) "All platforms" else p) },
                        onClick = { vm.sendTo(p); picking = false }, modifier = Modifier.testTag("chat-send-to-$p"))
                }
            }
        }
    }
    // Where room is short the label is too, so the choices stay on one row and chat gets the room.
    val room = LocalConfiguration.current.screenWidthDp / LocalDensity.current.fontScale
    val narrow = room < 400
    val sender: @Composable (Boolean) -> Unit = { brief ->
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(if (brief) "As" else "Send as", style = MaterialTheme.typography.labelMedium,
                modifier = Modifier.semantics { contentDescription = "Send as" })
            val options = if (state.canSendAsBot) listOf(SendAs.Broadcaster, SendAs.Bot) else listOf(SendAs.Broadcaster)
            options.forEach { option ->
                FilterChip(selected = state.sendAs == option || (option == SendAs.Broadcaster && state.sendAs == SendAs.Default),
                    onClick = { vm.sendAs(option) }, modifier = Modifier.testTag("chat-as-${option.wire}"),
                    label = { Text(if (option == SendAs.Bot) "Bot" else "Broadcaster") })
            }
        }
    }
    val input: @Composable () -> Unit = {
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(value = state.draft, onValueChange = vm::draft, placeholder = { Text("Send a message", maxLines = 1, overflow = TextOverflow.Ellipsis) }, singleLine = true,
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send), keyboardActions = KeyboardActions(onSend = { submit() }),
                modifier = Modifier.weight(1f).testTag("chat-input"))
            IconButton(onClick = ::submit, enabled = enabled, modifier = Modifier.testTag("chat-send")) {
                Icon(Icons.AutoMirrored.Filled.Send, contentDescription = "Send")
            }
        }
    }
    BoxWithConstraints(Modifier.fillMaxWidth().padding(start = 12.dp, end = 4.dp)) {
        val inline = compact && maxWidth >= 480.dp
        Column {
            when {
                state.sendTargets.isEmpty() -> Text("No platform can send right now.")
                !state.validTarget -> Text("Choose where to send.")
                !state.validSender -> Text("Choose who to send as.")
                state.filter != null && state.sendTo == ChatViewModel.ALL -> Text("Sending to all platforms", style = MaterialTheme.typography.labelSmall)
            }
            // One layout for both arrangements: the opening keyboard changes the arrangement, and a field that moved to
            // another place in the tree would lose the focus and close the keyboard again.
            BesideOrBelow(inline, controls = {
                val scroll = rememberScrollState()
                if (inline || compact) Row(verticalAlignment = Alignment.CenterVertically) {
                    val brief = this@BoxWithConstraints.maxWidth < 640.dp
                    Row(Modifier.weight(1f, fill = false).horizontalScroll(scroll), verticalAlignment = Alignment.CenterVertically) {
                        target(if (inline) brief else room < 300)
                        sender(if (inline) brief else narrow)
                    }
                    if (scroll.canScrollForward) Text("›")
                } else FlowRow { target(room < 300); sender(narrow) }
            }, input = input)
        }
    }
}

/** The send controls with the message field beside them ([inline]) or below them, without ever recreating the field. */
@Composable
private fun BesideOrBelow(inline: Boolean, controls: @Composable () -> Unit, input: @Composable () -> Unit) {
    Layout(content = { Box { controls() }; Box { input() } }) { children, constraints ->
        val loose = constraints.copy(minWidth = 0, minHeight = 0)
        val width = constraints.maxWidth
        if (inline) {
            val first = children[0].measure(loose.copy(maxWidth = width * 6 / 10))
            val gap = 8.dp.roundToPx()
            val field = (width - first.width - gap).coerceAtLeast(0)
            val second = children[1].measure(loose.copy(minWidth = field, maxWidth = field))
            val height = maxOf(first.height, second.height)
            layout(width, height) {
                first.placeRelative(0, (height - first.height) / 2)
                second.placeRelative(first.width + gap, (height - second.height) / 2)
            }
        } else {
            val first = children[0].measure(loose)
            val second = children[1].measure(loose.copy(minWidth = width))
            layout(width, first.height + second.height) {
                first.placeRelative(0, 0)
                second.placeRelative(0, first.height)
            }
        }
    }
}

/** The tools for one message and its author, each enabled as the platform allows, with the reason when it is not. */
@Composable
private fun ModerationDialog(line: ChatLine, caps: PlatformCapabilities, vm: ChatViewModel, onClose: () -> Unit) {
    val colors = LocalCuebotColors.current
    val uri = LocalUriHandler.current
    var confirmBan by remember { mutableStateOf(false) }
    var warning by remember { mutableStateOf<String?>(null) }

    val shared = ModAction.entries.map(caps::tool).filter { !it.canRun && it.note.isNotBlank() }
        .groupBy { Triple(it.state, it.note, it.websiteUrl) }.maxByOrNull { it.value.size }
        ?.takeIf { it.value.size >= 3 }?.key

    @Composable
    fun Tool(action: ModAction, label: String = action.label, tag: String = "mod-${action.wire}", enabled: Boolean = true, note: String? = null, run: () -> Unit) {
        val tool = caps.tool(action)
        if (!tool.canRun && shared == Triple(tool.state, tool.note, tool.websiteUrl) && note == null) return
        val canRun = tool.canRun && enabled
        Column(Modifier.fillMaxWidth()) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                TextButton(onClick = run, enabled = canRun, modifier = Modifier.testTag(tag)) { Text(label) }
                if (shared?.third != tool.websiteUrl && tool.state == ToolCapability.State.OnWebsite && tool.websiteUrl.startsWith("https://")) {
                    TextButton(onClick = { runCatching { uri.openUri(tool.websiteUrl) } }, modifier = Modifier.testTag("$tag-website")) { Text("On the website") }
                }
            }
            val why = note ?: tool.note.takeIf { it.isNotEmpty() && (!tool.canRun || tool.state == ToolCapability.State.Closest) }
            if (why != null) Text(why, color = colors.muted, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(start = 12.dp))
        }
    }

    AlertDialog(
        onDismissRequest = onClose,
        title = { Text(line.user.ifEmpty { "Message" }) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()).testTag("mod-dialog")) {
                Text("${line.platform} · ${line.userId}", color = colors.muted, style = MaterialTheme.typography.bodySmall)
                Text(line.text, modifier = Modifier.padding(vertical = 6.dp))
                shared?.let { (state, reason, url) ->
                    Text(reason)
                    if (state == ToolCapability.State.OnWebsite && url.startsWith("https://")) {
                        TextButton(onClick = { runCatching { uri.openUri(url) } }) { Text("On the website") }
                    }
                }
                Tool(ModAction.Delete, enabled = line.canDelete && !line.deleted,
                    note = if (!line.canDelete) "${line.platform} gave this message no id, so it cannot be deleted." else null) {
                    vm.moderate(line, ModAction.Delete); onClose()
                }
                val presets = caps.timeoutPresets
                if (presets.isEmpty()) Tool(ModAction.Timeout, "Timeout 10 min", "mod-timeout-600") { vm.moderate(line, ModAction.Timeout, 600); onClose() }
                presets.forEach { preset ->
                    Tool(ModAction.Timeout, "Timeout ${preset.label}", "mod-timeout-${preset.requestedSeconds}",
                        note = preset.note.ifEmpty { null }) { vm.moderate(line, ModAction.Timeout, preset.requestedSeconds); onClose() }
                }
                Tool(ModAction.Unban) { vm.moderate(line, ModAction.Unban); onClose() }
                Tool(ModAction.Warn) { warning = "" }
                HorizontalDivider()
                Tool(ModAction.Ban) { confirmBan = true }
            }
        },
        confirmButton = { TextButton(onClick = onClose) { Text("Close") } },
    )

    if (confirmBan) {
        AlertDialog(
            onDismissRequest = { confirmBan = false },
            title = { Text("Ban ${line.user}?") },
            text = { Text("They won’t be able to chat on ${line.platform} until you unban them.") },
            confirmButton = {
                TextButton(onClick = { vm.moderate(line, ModAction.Ban); confirmBan = false; onClose() }, modifier = Modifier.testTag("mod-ban-confirm")) {
                    Text("Ban", color = colors.bad)
                }
            },
            dismissButton = { TextButton(onClick = { confirmBan = false }) { Text("Cancel") } },
        )
    }

    warning?.let { reason ->
        val max = caps.tool(ModAction.Warn).maxReasonLength
        AlertDialog(
            onDismissRequest = { warning = null },
            title = { Text("Warn ${line.user}") },
            text = {
                Column {
                    OutlinedTextField(value = reason, onValueChange = { warning = if (max != null) it.take(max) else it },
                        label = { Text("Warning") }, modifier = Modifier.testTag("mod-warn-reason").semantics { contentDescription = "Warning text" })
                    Spacer(Modifier.size(4.dp))
                    caps.tool(ModAction.Warn).note.takeIf { it.isNotEmpty() }?.let { Text(it, color = colors.muted, style = MaterialTheme.typography.bodySmall) }
                }
            },
            confirmButton = {
                TextButton(onClick = { vm.moderate(line, ModAction.Warn, reason = reason); warning = null; onClose() }, enabled = reason.isNotBlank(),
                    modifier = Modifier.testTag("mod-warn-confirm")) { Text("Warn") }
            },
            dismissButton = { TextButton(onClick = { warning = null }) { Text("Cancel") } },
        )
    }
}
