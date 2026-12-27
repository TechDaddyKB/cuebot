package digital.techdaddy.cuebot.companion.ui

import digital.techdaddy.cuebot.companion.Alert
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.selection.selectable
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.semantics.clearAndSetSemantics
import digital.techdaddy.cuebot.companion.ui.deck.shownDeckGround
import digital.techdaddy.cuebot.companion.ui.deck.shownDeckIsDark
import digital.techdaddy.cuebot.companion.ui.mod.InviteDialog
import digital.techdaddy.cuebot.companion.ui.settings.PairingScreen
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.width
import androidx.compose.material.icons.filled.Menu
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.IconButton
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.NavigationDrawerItem
import androidx.compose.material3.PermanentDrawerSheet
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.rememberCoroutineScope
import digital.techdaddy.cuebot.companion.ui.theme.CuebotTheme
import kotlinx.coroutines.launch
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Chat
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.GridView
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.Lan
import androidx.compose.material.icons.filled.PanTool
import androidx.compose.material.icons.filled.Security
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.Wifi
import androidx.compose.material.icons.filled.KeyOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import digital.techdaddy.cuebot.companion.AppContainer
import digital.techdaddy.cuebot.companion.data.ConnectionStatus
import digital.techdaddy.cuebot.companion.ui.chat.ChatScreen
import digital.techdaddy.cuebot.companion.ui.chat.ChatViewModel
import digital.techdaddy.cuebot.companion.ui.dashboard.DashboardScreen
import digital.techdaddy.cuebot.companion.ui.dashboard.DashboardViewModel
import digital.techdaddy.cuebot.companion.ui.deck.DeckScreen
import digital.techdaddy.cuebot.companion.ui.deck.DeckViewModel
import digital.techdaddy.cuebot.companion.ui.mod.ApprovalsViewModel
import digital.techdaddy.cuebot.companion.ui.mod.ModScreen
import digital.techdaddy.cuebot.companion.ui.mod.ModViewModel
import digital.techdaddy.cuebot.core.portal.PortalSignIn
import digital.techdaddy.cuebot.companion.ui.settings.SettingsScreen
import digital.techdaddy.cuebot.companion.ui.settings.SettingsViewModel
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.core.PairingLink

enum class Tab(val label: String, val icon: ImageVector) {
    Deck("Deck", Icons.Filled.GridView),
    Dashboard("Dashboard", Icons.Filled.Speed),
    Chat("Chat", Icons.AutoMirrored.Filled.Chat),
    Mods("Mods", Icons.Filled.Groups),
    Settings("Settings", Icons.Filled.Settings),
}

/** Whether this Android asks the user before the app may reach the LAN (Android 17+, for apps targeting it). */
private const val LOCAL_NETWORK_SDK = 37

@Composable
fun RootScreen(container: AppContainer, startTab: Tab, pendingLink: String?, onLinkHandled: () -> Unit,
    openMods: String? = null, onModsHandled: () -> Unit = {},
) {
    var tab by rememberSaveable { mutableStateOf(startTab) }
    var streamMode by rememberSaveable { mutableStateOf(false) }
    val deck: DeckViewModel = viewModel(factory = viewModelFactory { initializer { DeckViewModel(container.connection, container.store, container.foreground) } })
    val dashboard: DashboardViewModel = viewModel(factory = viewModelFactory { initializer { DashboardViewModel(container.connection, container.store, container.foreground) } })
    val chat: ChatViewModel = viewModel(factory = viewModelFactory { initializer { ChatViewModel(container.connection, container.foreground) } })
    val settings: SettingsViewModel = viewModel(factory = viewModelFactory { initializer { SettingsViewModel(container.paired, container.connection, container.store, { container.memberships.all.value.size }) } })
    val mods: ModViewModel = viewModel(factory = viewModelFactory { initializer { ModViewModel(container.memberships, foreground = container.foreground, alert = container.alert, seen = container.store) } })
    // The approval queue is checked while the app is on screen, so the Mods tab can show how many changes wait.
    val approvals: ApprovalsViewModel = viewModel(factory = viewModelFactory { initializer { ApprovalsViewModel(container.connection, container.foreground, alert = container.alert, seen = container.store) } })
    val colors = LocalCuebotColors.current

    LocalNetworkPermission(container)

    // The mod portal's sign-in coming back from the browser. (Invite links are opened in the Mods tab: the manifest
    // routes only cuebot://pair and cuebot-portal://signin links to the app.)
    val modLink = pendingLink?.takeIf { it.startsWith("${PortalSignIn.RETURN_SCHEME}:") }
    LaunchedEffect(modLink) {
        if (modLink == null) return@LaunchedEffect
        streamMode = false
        tab = Tab.Mods
        mods.finishSignIn(modLink)
        onLinkHandled()
    }

    // The side menu (issue #45): a hamburger opens it and choosing a section closes it; "Keep menu open" in Settings
    // pins it beside the content on wide screens. Stream mode hides it with everything else.
    val values by container.store.values.collectAsStateWithLifecycle()
    val computers by container.paired.state.collectAsStateWithLifecycle()
    val waiting = approvals.state.collectAsStateWithLifecycle().value.pending.size
    val board by dashboard.state.collectAsStateWithLifecycle()
    val deckDark = shownDeckIsDark(deck, container)
    val deckGround = shownDeckGround(deck, container)
    val drawer = rememberDrawerState(DrawerValue.Closed)
    val focus = remember { FocusRequester() }
    var restoreFocus by remember { mutableStateOf(false) }
    LaunchedEffect(drawer.isOpen) {
        if (drawer.isOpen) restoreFocus = true
        else if (restoreFocus) {
            restoreFocus = false
            runCatching { focus.requestFocus() }
        }
    }
    val scope = rememberCoroutineScope()
    var pairing by rememberSaveable { mutableStateOf(false) }
    var joining by rememberSaveable { mutableStateOf(false) }
    val navigate: (Tab) -> Unit = {
        streamMode = false
        tab = it
        scope.launch { drawer.close() }
    }
    LaunchedEffect(openMods) {
        if (openMods != null) {
            if (openMods == Alert.APPROVALS) mods.showApprovals()
            pairing = false
            joining = false
            navigate(Tab.Mods)
            onModsHandled()
        }
    }
    if (pairing) PairingScreen(settings, close = { pairing = false })
    if (joining) InviteDialog(open = { link ->
        mods.openInvite(link).also { if (it == null) { joining = false; navigate(Tab.Mods) } }
    }, close = { joining = false })
    BackHandler(enabled = drawer.isOpen) { scope.launch { drawer.close() } }

    BoxWithConstraints(Modifier.fillMaxSize().background(deckGround?.takeIf { tab == Tab.Deck } ?: colors.ground)
        .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal))) {
        val pinned = !streamMode && values[MENU_PINNED_KEY] == "true" && maxWidth >= PINNED_MENU_MIN_WIDTH
        val rail = maxWidth < 840.dp
        val drawerWidth = minOf(320.dp, maxWidth - 48.dp)
        LaunchedEffect(pinned, streamMode) { if (pinned || streamMode) drawer.snapTo(DrawerValue.Closed) }
        val openMenu: (() -> Unit)? = if (pinned || streamMode) null else ({ scope.launch { drawer.open() } })
        val body: @Composable () -> Unit = {
            CompositionLocalProvider(LocalOpenMenu provides openMenu, LocalMenuBadge provides waiting, LocalMenuFocus provides focus,
                LocalNavigate provides navigate, LocalPair provides { pairing = true }, LocalJoin provides { joining = true }) {
                Scaffold(containerColor = colors.ground, contentColor = colors.text) { padding ->
                    val bottom = if (tab == Tab.Deck) 0.dp else padding.calculateBottomPadding()
                    Box(Modifier.fillMaxSize().padding(bottom = bottom).consumeWindowInsets(PaddingValues(bottom = bottom))) {
                        when (tab) {
                            Tab.Deck -> DeckScreen(deck, container, streamMode, onStreamMode = { streamMode = it }, goToSettings = { tab = Tab.Settings })
                            Tab.Dashboard -> DashboardScreen(dashboard, container, goToSettings = { tab = Tab.Settings })
                            Tab.Chat -> ChatScreen(chat, container, board, goToSettings = { tab = Tab.Settings })
                            Tab.Mods -> ModScreen(mods, approvals, computers.active?.name)
                            Tab.Settings -> SettingsScreen(settings)
                        }
                    }
                }
            }
        }
        ModalNavigationDrawer(
            drawerState = drawer, gesturesEnabled = drawer.isOpen && !pinned,
            drawerContent = {
                // As below: over a deck, the open menu matches the deck so the clock stays readable on both.
                CuebotTheme(dark = deckDark.takeIf { tab == Tab.Deck } ?: colors.isDark) {
                    ModalDrawerSheet(Modifier.width(drawerWidth), drawerContainerColor = LocalCuebotColors.current.card) {
                        if (!pinned && !streamMode) MenuItems(tab, waiting, navigate)
                    }
                }
            },
        ) {
            Row {
                // Beside a deck the menu follows the deck's light or dark, so the status bar reads well over both.
                if (pinned) CuebotTheme(dark = deckDark.takeIf { tab == Tab.Deck } ?: colors.isDark) {
                    PermanentDrawerSheet(Modifier.width(if (rail) 112.dp else 220.dp), drawerContainerColor = LocalCuebotColors.current.card) {
                        MenuItems(tab, waiting, navigate, rail)
                    }
                }
                body()
            }
        }
    }

    if (pendingLink != null && modLink == null) {
        val endpoint = remember(pendingLink) { runCatching { PairingLink.parse(pendingLink) } }
        endpoint.onSuccess { e ->
            AlertDialog(
                onDismissRequest = onLinkHandled,
                title = { Text("Pair with ${e.name}?") },
                text = { Text("${e.host}:${e.apiPort}\n\n$PAIR_WARNING") },
                confirmButton = {
                    TextButton(onClick = { settings.pair(pendingLink); onLinkHandled(); navigate(Tab.Deck) }, modifier = Modifier.testTag("link-pair")) { Text("Pair") }
                },
                dismissButton = { TextButton(onClick = onLinkHandled) { Text("Cancel") } },
            )
        }.onFailure { error ->
            AlertDialog(
                onDismissRequest = onLinkHandled,
                title = { Text("Could not pair") },
                text = { Text((error as? PairingLink.Failure)?.let(SettingsViewModel::describe) ?: "That is not a Cuebot pairing code.") },
                confirmButton = { TextButton(onClick = onLinkHandled) { Text("OK") } },
            )
        }
    }
}

/** The setting (a "true" string in the app's settings) that keeps the side menu open on wide screens. */
const val MENU_PINNED_KEY = "menu.pinned"

/** From this width (a tablet, or a phone turned sideways) "Keep menu open" pins the menu; narrower screens use the hamburger. */
val PINNED_MENU_MIN_WIDTH = 600.dp

/** Opens the side menu; null where there is no hamburger (the menu is pinned open, or stream mode). */
internal val LocalPair = compositionLocalOf<() -> Unit> { {} }
internal val LocalJoin = compositionLocalOf<() -> Unit> { {} }
internal val LocalNavigate = compositionLocalOf<(Tab) -> Unit> { {} }
private val LocalMenuFocus = compositionLocalOf { FocusRequester() }
val LocalOpenMenu = compositionLocalOf<(() -> Unit)?> { null }

/** How many mod changes wait for the streamer's OK: a dot on the hamburger, a count beside Mods. */
val LocalMenuBadge = compositionLocalOf { 0 }

@Composable
internal fun shortWindow(): Boolean {
    val density = LocalDensity.current
    val bars = WindowInsets.systemBars
    val usable = LocalWindowInfo.current.containerSize.height - bars.getTop(density) - bars.getBottom(density)
    return with(density) { usable.toDp() < 480.dp }
}

/** The hamburger for a section's top bar; nothing where the menu is pinned open. */
@Composable
fun MenuButton() {
    val open = LocalOpenMenu.current ?: return
    val waiting = LocalMenuBadge.current
    val description = if (waiting > 0) "Menu, $waiting waiting in Mods" else "Menu"
    val symbol: @Composable () -> Unit = {
        BadgedBox(badge = { if (waiting > 0) Badge() }) { Icon(Icons.Filled.Menu, description) }
    }
    if (LocalConfiguration.current.smallestScreenWidthDp >= 600 && LocalDensity.current.fontScale < 1.5f) {
        TextButton(onClick = open, modifier = Modifier.focusRequester(LocalMenuFocus.current).testTag("menu-button")) { symbol(); Text(" Menu", Modifier.clearAndSetSemantics { }) }
    } else IconButton(onClick = open, modifier = Modifier.focusRequester(LocalMenuFocus.current).testTag("menu-button"), content = symbol)
}

/** The sections, as the side menu lists them. Each keeps the test tag the bottom bar used ("tab-deck"...). */
@Composable
private fun MenuItems(selected: Tab, waiting: Int, choose: (Tab) -> Unit, rail: Boolean = false) {
    val short = shortWindow()
    Column(Modifier.fillMaxHeight().verticalScroll(rememberScrollState()).padding(horizontal = if (rail) 4.dp else 12.dp).testTag("side-menu")) {
        if (!rail) Text("Cuebot Companion", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold,
            modifier = Modifier.padding(horizontal = 16.dp, vertical = if (short) 4.dp else 20.dp))
        Tab.entries.forEach { t ->
            if (short && !rail) {
                Row(Modifier.fillMaxWidth().heightIn(min = 48.dp)
                    .background(if (selected == t) MaterialTheme.colorScheme.secondaryContainer else Color.Transparent)
                    .selectable(selected == t, onClick = { choose(t) }).padding(horizontal = 12.dp)
                    .testTag("tab-${t.name.lowercase()}"), verticalAlignment = Alignment.CenterVertically) {
                    Icon(t.icon, null)
                    Text(t.label, modifier = Modifier.weight(1f).padding(horizontal = 12.dp))
                    if (t == Tab.Mods && waiting > 0) Badge { Text("$waiting") }
                }
            } else if (rail || LocalDensity.current.fontScale >= 1.5f) {
                Column(Modifier.fillMaxWidth().heightIn(min = 48.dp)
                    .background(if (selected == t) MaterialTheme.colorScheme.secondaryContainer else Color.Transparent)
                    .selectable(selected == t, onClick = { choose(t) }).padding(vertical = 8.dp)
                    .testTag("tab-${t.name.lowercase()}"), horizontalAlignment = Alignment.CenterHorizontally) {
                    BadgedBox(badge = { if (t == Tab.Mods && waiting > 0) Badge { Text("$waiting") } }) { Icon(t.icon, null) }
                    Text(t.label, style = MaterialTheme.typography.labelLarge, textAlign = TextAlign.Center)
                }
            } else NavigationDrawerItem(
                label = { Text(t.label) },
                icon = { Icon(t.icon, contentDescription = null) },
                selected = selected == t,
                onClick = { choose(t) },
                badge = if (t == Tab.Mods && waiting > 0) ({ Badge { Text("$waiting") } }) else null,
                modifier = Modifier.padding(vertical = 2.dp).testTag("tab-${t.name.lowercase()}"),
            )
        }
    }
}

/** On Android 17+ asks for local network access once a Cuebot is paired, and checks again when it is granted. */
@Composable
private fun LocalNetworkPermission(container: AppContainer) {
    if (Build.VERSION.SDK_INT < LOCAL_NETWORK_SDK) return
    val context = LocalContext.current
    val cuebots by container.paired.state.collectAsStateWithLifecycle()
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) container.connection.check()
    }
    LaunchedEffect(cuebots.activeId) {
        if (cuebots.activeId != null && ContextCompat.checkSelfPermission(context, LOCAL_NETWORK) != PackageManager.PERMISSION_GRANTED) {
            launcher.launch(LOCAL_NETWORK)
        }
    }
}

private const val LOCAL_NETWORK = "android.permission.ACCESS_LOCAL_NETWORK"
private const val DEMO_URL = "https://cuebot-test.techdaddydigital.com/"
private const val GET_CUEBOT_URL = "https://techdaddydigital.com/cuebot/"

/** Shown instead of a tab's content when there is nothing to talk to yet, or Cuebot cannot be reached. */
@Composable
fun ConnectionGate(container: AppContainer, goToSettings: () -> Unit, content: @Composable () -> Unit) {
    val status by container.connection.status.collectAsStateWithLifecycle()
    val navigate = LocalNavigate.current
    val pair = LocalPair.current
    when (val s = status) {
        ConnectionStatus.Unpaired -> AdaptivePage(480.dp, 880.dp, setup = true, first = { _, _ ->
            val uri = LocalUriHandler.current
            val memberships by container.memberships.all.collectAsStateWithLifecycle()
            Text("Use your phone as a remote", style = MaterialTheme.typography.headlineSmall)
            Text(PAIR_WARNING)
            Button(onClick = pair, modifier = Modifier.testTag("gate-pair")) { Text("Pair a Cuebot") }
            Text("Helping a streamer? Use their invite.")
            OutlinedButton(onClick = LocalJoin.current, modifier = Modifier.testTag("gate-join")) { Text("Join with an invite") }
            if (memberships.isNotEmpty()) TextButton(onClick = { navigate(Tab.Mods) }) { Text("Open my streams") }
            androidx.compose.foundation.layout.FlowRow {
                TextButton(onClick = { uri.openUri(DEMO_URL) }, modifier = Modifier.testTag("gate-demo")) { Text("Try a demo Cuebot") }
                TextButton(onClick = { uri.openUri(GET_CUEBOT_URL) }, modifier = Modifier.testTag("gate-get-cuebot")) { Text("Get Cuebot") }
            }
        }) { PairHelp() }
        ConnectionStatus.Unauthorized -> Unavailable(Icons.Filled.KeyOff, "Pair again",
            "${container.connection.endpoint?.name ?: "Cuebot"} no longer accepts this pairing. Scan a fresh code from your computer.") {
            Button(onClick = pair) { Text("Pair again") }
            TextButton(onClick = goToSettings) { Text("Paired Cuebots") }
        }
        is ConnectionStatus.Unreachable -> UnreachableCard(container, s.message, goToSettings)
        ConnectionStatus.Checking -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { Text("Checking connection…") }
        is ConnectionStatus.Online -> content()
    }
}

private const val PAIR_WARNING = "Pair only with your own Cuebot. A paired device has full control."

@Composable
internal fun PairHelp() {
    var more by rememberSaveable { mutableStateOf(false) }
    Text("On your computer, open Buttons › Pair the Cuebot phone app. Under Phone app and REST API › Pair a phone, turn on Show pairing code. Scan it here. Keep the code off stream.")
    Text("Use the same home network as your computer.")
    TextButton(onClick = { more = !more }) { Text("Can’t find the code?") }
    if (more) {
        Text("Open Connect › Servers. If Servers is hidden, click Show 1 more. Open Phone app and REST API. Older versions call it REST API. Choose your home network under Address or click Refresh. Follow any orange instructions.")
        NetworkChecks()
    }
}

@Composable
fun Unavailable(icon: ImageVector, title: String, message: String, action: (@Composable () -> Unit)? = null) {
    val colors = LocalCuebotColors.current
    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(32.dp),
        verticalArrangement = Arrangement.Center,
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(icon, contentDescription = null, tint = colors.muted, modifier = Modifier.size(48.dp))
        Spacer(Modifier.size(12.dp))
        Text(title, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold, textAlign = TextAlign.Center)
        Spacer(Modifier.size(8.dp))
        Text(message, color = colors.muted, textAlign = TextAlign.Center, modifier = Modifier.widthIn(max = 420.dp))
        if (action != null) {
            Spacer(Modifier.size(20.dp))
            action()
        }
    }
}

@Composable
private fun UnreachableCard(container: AppContainer, message: String, settings: () -> Unit) {
    val context = LocalContext.current
    val endpoint = container.connection.endpoint
    AdaptivePage(560.dp, 940.dp, setup = true, first = { _, _ ->
        Text("Can’t reach ${endpoint?.name ?: "Cuebot"}", style = MaterialTheme.typography.headlineSmall, modifier = Modifier.testTag("unreachable"))
        endpoint?.let { Text("Tried ${it.apiBase}", fontFamily = FontFamily.Monospace) }
        Text("The connection to your computer failed.")
        Button(onClick = { container.connection.check() }, modifier = Modifier.testTag("retry")) { Text("Retry") }
        OutlinedButton(onClick = settings) { Text("Paired Cuebots") }
        TextButton(onClick = {
            context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", context.packageName, null)))
        }) { Text("Device settings") }
        Text(message, style = MaterialTheme.typography.bodySmall)
    }) { NetworkChecks(endpoint?.apiPort ?: 7475, endpoint?.httpPort ?: 7474) }
}

@Composable
private fun NetworkChecks(api: Int = 7475, deck: Int = 7474) {
    val uri = LocalUriHandler.current
    Check(Icons.Filled.Computer, "Open Cuebot on your computer. Connect both devices to the same home network.")
    if (Build.VERSION.SDK_INT >= LOCAL_NETWORK_SDK) Check(Icons.Filled.PanTool, "Allow Nearby devices for Cuebot Companion.")
    Check(Icons.Filled.Lan, "On a trusted network, open Connect › Servers › Network and security. Turn on Allow LAN connections. If Servers is hidden, click Show 1 more.")
    Check(Icons.Filled.Wifi, "Turn on Phone app and REST API and HTTP server. If HTTP server is hidden, click Show … more settings. Check both Address fields. 127.0.0.1 only works on the computer. Use the computer’s home network address or 0.0.0.0 for all interfaces. Click Apply and restart servers. This briefly interrupts connected tools.")
    Check(Icons.Filled.Security, "Check that the firewall allows the API and deck ports ($api and $deck) on your home network. The defaults are 7475 and 7474.")
    TextButton(onClick = { uri.openUri("https://techdaddykb.github.io/cuebot/guides/help/troubleshooting/") }) { Text("Troubleshooting") }
}

@Composable
private fun Check(icon: ImageVector, text: String) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
        Spacer(Modifier.size(10.dp))
        Text(text, style = MaterialTheme.typography.bodyMedium)
    }
}

/** The thin "Reconnecting…" bar over a live view. */
@Composable
fun ReconnectingBar(busy: Boolean = false) {
    Row(
        Modifier.fillMaxWidth().background(LocalCuebotColors.current.warn).padding(vertical = 4.dp),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        CircularProgressIndicator(Modifier.size(12.dp), color = Color.Black, strokeWidth = 2.dp)
        Spacer(Modifier.size(8.dp))
        // Black on Cuebot's amber reads in light and dark.
        Text(if (busy) "Cuebot is busy. Reconnecting…" else "Reconnecting…", color = Color.Black, style = MaterialTheme.typography.labelMedium, modifier = Modifier.testTag("reconnecting"))
    }
}
