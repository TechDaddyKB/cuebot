package digital.techdaddy.cuebot.companion.ui.settings

import digital.techdaddy.cuebot.companion.ui.MenuButton
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.OpenInNew
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Feedback
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.QrCodeScanner
import androidx.compose.material.icons.filled.Share
import androidx.compose.material.icons.filled.StarRate
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import androidx.compose.material3.AlertDialog
import androidx.core.net.toUri
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemColors
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.Switch
import androidx.compose.foundation.selection.toggleable
import androidx.compose.ui.semantics.Role
import digital.techdaddy.cuebot.core.FeedGroup
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import digital.techdaddy.cuebot.companion.BuildConfig
import digital.techdaddy.cuebot.companion.data.ConnectionStatus
import digital.techdaddy.cuebot.companion.data.PairedCuebot
import digital.techdaddy.cuebot.companion.ui.theme.Appearance
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsScreen(vm: SettingsViewModel) {
    val colors = LocalCuebotColors.current
    val cuebots by vm.cuebots.collectAsStateWithLifecycle()
    val status by vm.status.collectAsStateWithLifecycle()
    val settings by vm.settings.collectAsStateWithLifecycle()
    var pairing by rememberSaveable { mutableStateOf(false) }
    var renaming by remember { mutableStateOf<PairedCuebot?>(null) }
    var feedback by rememberSaveable { mutableStateOf(false) }
    val context = LocalContext.current
    val uri = LocalUriHandler.current
    val rowColors = ListItemDefaults.colors(containerColor = colors.card)

    Column(Modifier.fillMaxSize()) {
        TopAppBar(title = { Text("Settings") }, navigationIcon = { MenuButton() }, colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground))
        LazyColumn(Modifier.fillMaxSize().testTag("settings")) {
            item { Header("Paired Cuebots") }
            items(cuebots.all, key = { it.id }) { entry ->
                var menu by remember { mutableStateOf(false) }
                ListItem(
                    headlineContent = { Text(entry.name) },
                    supportingContent = { Text("${entry.host}:${entry.apiPort}", fontFamily = FontFamily.Monospace, color = colors.muted) },
                    leadingContent = {
                        Box(Modifier.padding(start = 4.dp)) {
                            if (entry.id == cuebots.activeId) Icon(Icons.Filled.Check, contentDescription = "In use", tint = MaterialTheme.colorScheme.primary)
                            else Icon(Icons.Filled.Check, contentDescription = null, tint = colors.card)
                        }
                    },
                    trailingContent = {
                        Box {
                            IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, contentDescription = "More for ${entry.name}") }
                            DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                                DropdownMenuItem(text = { Text("Rename") }, onClick = { menu = false; renaming = entry })
                                DropdownMenuItem(text = { Text("Remove", color = colors.bad) }, onClick = { menu = false; vm.remove(entry.id) })
                            }
                        }
                    },
                    colors = rowColors,
                    modifier = Modifier.clickable { vm.activate(entry.id) }.testTag("cuebot-${entry.host}"),
                )
                HorizontalDivider(color = colors.line)
            }
            item {
                ListItem(
                    headlineContent = { Text("Pair a Cuebot", color = MaterialTheme.colorScheme.primary) },
                    leadingContent = { Icon(Icons.Filled.QrCodeScanner, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
                    colors = rowColors,
                    modifier = Modifier.clickable { pairing = true }.testTag("pair-button"),
                )
            }
            item { Footer("Tap a Cuebot to use it. Use ⋮ to rename or remove one.") }

            item { Header("Appearance") }
            item {
                val current = vm.appearance(settings)
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp).testTag("appearance-picker")) {
                    Appearance.entries.forEachIndexed { i, a ->
                        SegmentedButton(
                            selected = a == current, onClick = { vm.setAppearance(a) },
                            shape = SegmentedButtonDefaults.itemShape(i, Appearance.entries.size),
                            label = { Text(a.label) },
                            modifier = Modifier.testTag("appearance-${a.key}"),
                        )
                    }
                }
            }

            item { Header("Chat page") }
            item {
                val card = vm.eventsCard(settings)
                Column(Modifier.testTag("events-settings")) {
                    SwitchRow("Show the events card", card.visible, "events-visible", rowColors) { vm.setEventsCardVisible(it) }
                    if (card.visible) FeedGroup.entries.forEach { g ->
                        SwitchRow(g.label, g in card.groups, "events-group-${g.key}", rowColors) { vm.setEventGroup(g, it) }
                    }
                }
            }
            item { Footer("Recent follows, subs, tips and raids from every platform, beside chat when there's room for both, above it otherwise. On this phone only.") }

            item { Header("Menu") }
            item { SwitchRow("Keep menu open", vm.menuPinned(settings), "menu-pinned", rowColors) { vm.setMenuPinned(it) } }
            item { Footer("On wide screens, such as tablets or a phone turned sideways, the side menu stays beside the page. Otherwise the menu button opens it.") }

            item { Header("About") }
            item { ListItem(headlineContent = { Text("App") }, trailingContent = { Text(BuildConfig.VERSION_NAME) }, colors = rowColors) }
            (status as? ConnectionStatus.Online)?.status?.app?.let { app ->
                item { ListItem(headlineContent = { Text("Cuebot") }, trailingContent = { Text(app.version) }, colors = rowColors) }
                item { ListItem(headlineContent = { Text("API") }, trailingContent = { Text(app.apiVersion) }, colors = rowColors) }
            }
            item {
                ListItem(
                    headlineContent = { Text("Troubleshooting", color = MaterialTheme.colorScheme.primary) },
                    trailingContent = { Icon(Icons.AutoMirrored.Filled.OpenInNew, contentDescription = "Opens in browser", tint = MaterialTheme.colorScheme.primary) },
                    colors = rowColors,
                    modifier = Modifier.clickable { uri.openUri("https://techdaddykb.github.io/cuebot/guides/help/troubleshooting/") },
                )
            }
            item { ActionRow("Send feedback", Icons.Filled.Feedback, "settings-feedback", rowColors) { feedback = true } }
            // Only once the app is on Google Play: until then the store page does not exist.
            if (BuildConfig.ON_PLAY_STORE) item { ActionRow("Rate the app", Icons.Filled.StarRate, "settings-rate", rowColors) { rateApp(context) } }
            item { ActionRow("Share the app", Icons.Filled.Share, "settings-share", rowColors) { shareApp(context) } }
        }
    }

    if (pairing) PairingScreen(vm, close = { pairing = false })
    if (feedback) FeedbackDialog(vm, close = { feedback = false })
    renaming?.let { entry ->
        var name by remember(entry.id) { mutableStateOf(entry.name) }
        AlertDialog(
            onDismissRequest = { renaming = null },
            title = { Text("Rename") },
            text = { OutlinedTextField(name, { name = it }, singleLine = true, label = { Text("Name") }) },
            confirmButton = { TextButton(onClick = { vm.rename(entry.id, name); renaming = null }) { Text("Save") } },
            dismissButton = { TextButton(onClick = { renaming = null }) { Text("Cancel") } },
        )
    }
}

@Composable
private fun Header(text: String) {
    Text(text.uppercase(), color = LocalCuebotColors.current.muted, style = MaterialTheme.typography.labelMedium,
        modifier = Modifier.padding(start = 16.dp, top = 24.dp, bottom = 8.dp).semantics { heading() })
}

@Composable
private fun ActionRow(text: String, icon: ImageVector, tag: String, colors: ListItemColors, onClick: () -> Unit) {
    ListItem(
        headlineContent = { Text(text, color = MaterialTheme.colorScheme.primary) },
        leadingContent = { Icon(icon, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
        colors = colors,
        modifier = Modifier.clickable(onClick = onClick).testTag(tag),
    )
}

/** Opens the app's page in the Play Store, or in the browser on a device without it. */
private fun rateApp(context: Context) {
    val id = context.packageName
    try {
        context.startActivity(Intent(Intent.ACTION_VIEW, "market://details?id=$id".toUri()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    } catch (_: ActivityNotFoundException) {
        context.startActivity(Intent(Intent.ACTION_VIEW, "https://play.google.com/store/apps/details?id=$id".toUri()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }
}

private fun shareApp(context: Context) {
    val send = Intent(Intent.ACTION_SEND).setType("text/plain")
        .putExtra(Intent.EXTRA_TEXT, "Cuebot Companion is a phone remote for Cuebot, a free stream automation app: https://techdaddydigital.com/cuebot/")
    context.startActivity(Intent.createChooser(send, "Share Cuebot Companion"))
}

@Composable
private fun Footer(text: String) {
    Text(text, color = LocalCuebotColors.current.muted, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
}

@Composable
private fun SwitchRow(text: String, checked: Boolean, tag: String, colors: ListItemColors, change: (Boolean) -> Unit) {
    ListItem(
        headlineContent = { Text(text) },
        trailingContent = { Switch(checked = checked, onCheckedChange = null) },
        colors = colors,
        modifier = Modifier.toggleable(value = checked, role = Role.Switch, onValueChange = change).testTag(tag),
    )
}
