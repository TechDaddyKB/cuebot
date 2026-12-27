package digital.techdaddy.cuebot.companion.ui.mod

import digital.techdaddy.cuebot.core.portal.PortalTarget
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.runtime.key
import digital.techdaddy.cuebot.companion.ui.AdaptivePage
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.LiveRegionMode
import digital.techdaddy.cuebot.companion.ui.DialogBarIcons
import digital.techdaddy.cuebot.companion.ui.MenuButton
import android.Manifest
import android.content.ActivityNotFoundException
import android.content.ClipboardManager
import android.content.pm.PackageManager
import android.net.Uri
import android.text.format.DateUtils
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.browser.customtabs.CustomTabsIntent
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.ContentPaste
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.Image
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.QrCodeScanner
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import digital.techdaddy.cuebot.companion.data.Membership
import digital.techdaddy.cuebot.companion.ui.settings.QrImageReader
import digital.techdaddy.cuebot.companion.ui.settings.QrScanner
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.core.PendingChange
import kotlinx.coroutines.launch

/**
 * The Mods tab. For a mod: the streamers this phone mods for, joining with an invite, and the portal itself. For the
 * streamer: their mods' changes waiting for an OK on the paired Cuebot.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ModScreen(vm: ModViewModel, approvals: ApprovalsViewModel, computer: String?) {
    val state by vm.state.collectAsStateWithLifecycle()
    val context = LocalContext.current
    LaunchedEffect(vm) {
        vm.browser.collect { url ->
            try {
                CustomTabsIntent.Builder().setShowTitle(true).build().launchUrl(context, Uri.parse(url))
            } catch (e: ActivityNotFoundException) {
                vm.noBrowser()
            }
        }
    }
    when (val s = state) {
        ModState.Home -> Home(vm, approvals, computer)
        is ModState.Portal -> PortalScreen(vm, s)
        else -> Flow(vm, s)
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Home(vm: ModViewModel, approvals: ApprovalsViewModel, computer: String?) {
    val colors = LocalCuebotColors.current
    val memberships by vm.all.collectAsStateWithLifecycle()
    val notice by vm.notice.collectAsStateWithLifecycle()
    val queue by approvals.state.collectAsStateWithLifecycle()
    var joining by rememberSaveable { mutableStateOf(false) }
    var renaming by remember { mutableStateOf<Membership?>(null) }
    val rowColors = ListItemDefaults.colors(containerColor = colors.card)

    Column(Modifier.fillMaxSize()) {
        TopAppBar(title = { Text("Mods") }, navigationIcon = { MenuButton() }, colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground))
        AdaptivePage(640.dp, 1120.dp, Modifier.testTag("mods"), split = computer != null, first = { _, _ ->
            notice?.let { n -> Note(n) { vm.notice.value = null } }
            if (computer != null) {
                Header("Waiting for your OK · $computer")
                if (queue.pending.none { it.id == queue.messageId }) queue.message?.let { Note(it, approvals::clearMessage) }
                when {
                    queue.unavailable != null -> Footer(queue.unavailable.orEmpty())
                    queue.tooOld -> Footer("Update Cuebot on your computer to review changes.")
                    !queue.loaded -> Footer("Checking what’s waiting…")
                    queue.pending.isEmpty() -> Footer("Nothing waiting")
                }
                // Keyed, so a tap that began on one change never lands on another when the list changes under the finger.
                queue.pending.forEach { change -> key(change.id) {
                    PendingRow(change, change.id in queue.conflicts, change.id in queue.deciding,
                        approve = { approvals.approve(change) }, reject = { approvals.reject(change) })
                    if (change.id == queue.messageId) queue.message?.let { Note(it, approvals::clearMessage) }
                } }
                if (queue.pending.any { !it.isRequest }) Footer("Unanswered mod changes expire after 7 days.")
            } else Footer("No Cuebot paired on this phone.")
        }) { _ ->
            Header("Streamers you mod for")
            memberships.forEach { m -> key(m.relay) {
                var menu by remember { mutableStateOf(false) }
                ListItem(
                    headlineContent = { Text(m.name) },
                    supportingContent = { Text(listOf("Signed in as ${m.member}", m.role).filter { it.isNotBlank() }.joinToString(" · "), color = colors.muted) },
                    leadingContent = { Icon(Icons.Filled.Groups, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
                    trailingContent = {
                        Box {
                            IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, contentDescription = "More for ${m.name}") }
                            DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                                DropdownMenuItem(text = { Text("Rename") }, onClick = { menu = false; renaming = m })
                                DropdownMenuItem(text = { Text("Forget on this phone", color = colors.bad) }, onClick = { menu = false; vm.forget(m) })
                            }
                        }
                    },
                    colors = rowColors,
                    modifier = Modifier.clickable { vm.resume(m) }.testTag("membership-${m.relay}"),
                )
                HorizontalDivider(color = colors.line)
            } }
            Column {
                ListItem(
                    headlineContent = { Text("Join with an invite", color = MaterialTheme.colorScheme.primary) },
                    leadingContent = { Icon(Icons.Filled.QrCodeScanner, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
                    colors = rowColors,
                    modifier = Modifier.clickable { joining = true }.testTag("join-button"),
                )
            }
            Footer("Scan the streamer’s invite or paste their link. No pairing needed.")
            if (memberships.isNotEmpty()) Footer("Tap one to open its mod portal. Use ⋮ to give it the streamer's name.")
        }
    }
    renaming?.let { m ->
        var name by remember(m.relay) { mutableStateOf(m.name) }
        AlertDialog(
            onDismissRequest = { renaming = null },
            title = { Text("Rename") },
            text = { OutlinedTextField(name, { name = it }, singleLine = true, label = { Text("Whose stream is it?") }) },
            confirmButton = { TextButton(onClick = { vm.rename(m, name); renaming = null }) { Text("Save") } },
            dismissButton = { TextButton(onClick = { renaming = null }) { Text("Cancel") } },
        )
    }
    if (joining) InviteDialog(open = { link -> vm.openInvite(link).also { if (it == null) joining = false } }, close = { joining = false })
}

@Composable
private fun PendingRow(change: PendingChange, conflict: Boolean, deciding: Boolean, approve: () -> Unit, reject: () -> Unit) {
    val colors = LocalCuebotColors.current
    Card(
        colors = CardDefaults.cardColors(containerColor = colors.card),
        modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 4.dp).testTag("pending-${change.id}"),
    ) {
        Column(Modifier.padding(14.dp)) {
            Text(change.summary, fontWeight = FontWeight.SemiBold)
            val ago = when {
                change.at <= 0 -> ""
                System.currentTimeMillis() - change.at < DateUtils.MINUTE_IN_MILLIS -> "Just now"
                else -> DateUtils.getRelativeTimeSpanString(change.at).toString()
            }
            val who = if (change.isRequest) "Cuebot question" else listOf(change.member, change.area, change.target)
                .filter { it.isNotBlank() }.joinToString(" · ")
            Text(listOf(who, ago).filter { it.isNotBlank() }.joinToString(" · "), color = colors.muted, style = MaterialTheme.typography.bodySmall)
            FlowRow(Modifier.padding(top = 8.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Button(enabled = !deciding, onClick = approve, modifier = Modifier.testTag("approve-${change.id}")) { Text(if (conflict) "Approve anyway" else "Approve") }
                OutlinedButton(enabled = !deciding, onClick = reject, modifier = Modifier.testTag("reject-${change.id}")) { Text("Reject") }
            }
        }
    }
}

/** Scanning an invite's QR code, a picture of it, or its link from the clipboard. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun InviteDialog(open: (String) -> String?, close: () -> Unit) {
    val context = LocalContext.current
    val colors = LocalCuebotColors.current
    val scope = rememberCoroutineScope()
    val hasCamera = context.packageManager.hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY)
    var cameraAllowed by rememberSaveable {
        mutableStateOf(ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED)
    }
    var error by rememberSaveable { mutableStateOf<String?>(null) }
    val cameraPermission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { cameraAllowed = it }
    LaunchedEffect(Unit) { if (hasCamera && !cameraAllowed) cameraPermission.launch(Manifest.permission.CAMERA) }
    val pickImage = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            val codes = QrImageReader.codes(context, uri)
            error = when {
                codes == null -> "That image could not be opened."
                codes.isEmpty() -> "No QR code found. Choose a picture that shows the whole code."
                else -> open(codes.first())
            }
        }
    }

    Dialog(onDismissRequest = close, properties = DialogProperties(usePlatformDefaultWidth = false, decorFitsSystemWindows = false)) {
        DialogBarIcons()
        Scaffold(
            containerColor = colors.ground,
            contentColor = colors.text,
            topBar = {
                TopAppBar(
                    title = { Text("Join with an invite") },
                    navigationIcon = { IconButton(onClick = close) { Icon(Icons.Filled.Close, contentDescription = "Cancel") } },
                    colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground),
                )
            },
        ) { padding ->
            AdaptivePage(480.dp, 880.dp, Modifier.padding(padding), setup = true, scanner = true, first = { height, _ ->
                if (hasCamera && cameraAllowed) {
                    QrScanner(onCode = { error = open(it) }, wanted = { PortalTarget.parse(it)?.invite != null }, modifier = Modifier.fillMaxWidth().height(minOf(300.dp, height * 0.35f)).clip(RoundedCornerShape(12.dp)).testTag("invite-scanner"))
                } else Text("Camera access is off. Choose a picture or paste a link.")
            }) { _ ->
                val rowColors = ListItemDefaults.colors(containerColor = colors.card)
                ListItem(
                    headlineContent = { Text("Paste the invite link") },
                    leadingContent = { Icon(Icons.Filled.ContentPaste, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
                    colors = rowColors,
                    modifier = Modifier.clip(RoundedCornerShape(topStart = 12.dp, topEnd = 12.dp)).testTag("invite-paste").clickable {
                        val clip = context.getSystemService(ClipboardManager::class.java)?.primaryClip
                        val text = clip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()?.trim()
                        error = if (text.isNullOrEmpty()) "There is no link on the clipboard. Copy the invite link the streamer sent first." else open(text)
                    },
                )
                ListItem(
                    headlineContent = { Text("Choose a picture of the QR code") },
                    leadingContent = { Icon(Icons.Filled.Image, contentDescription = null, tint = MaterialTheme.colorScheme.primary) },
                    colors = rowColors,
                    modifier = Modifier.clip(RoundedCornerShape(bottomStart = 12.dp, bottomEnd = 12.dp)).testTag("invite-image")
                        .clickable { pickImage.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                )
                Text("On the computer, open Chat › Mod portal › Invite a mod › Make invite link. Each invite works once for one account.",
                    color = colors.muted, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(vertical = 8.dp))
                error?.let { Text(it, color = colors.bad, modifier = Modifier.padding(top = 8.dp).testTag("invite-error").semantics { liveRegion = LiveRegionMode.Assertive }) }
            }
        }
    }
}

/** The steps between an invite and the portal: connecting, choosing a provider, the browser, a problem. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Flow(vm: ModViewModel, state: ModState) {
    val colors = LocalCuebotColors.current
    BackHandler { vm.home() }
    val title = when (state) {
        is ModState.Busy -> state.title
        is ModState.Providers -> if (state.joining) "Join as a mod" else "Sign in again"
        is ModState.InBrowser -> "Signing in"
        else -> "Something went wrong"
    }
    Column(Modifier.fillMaxSize()) {
        TopAppBar(
            title = { Text(title) },
            navigationIcon = { IconButton(onClick = vm::home) { Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back") } },
            colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground),
        )
        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp).testTag("mod-flow"), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            when (state) {
                is ModState.Busy -> Row(verticalAlignment = Alignment.CenterVertically) {
                    CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                    Spacer(Modifier.size(12.dp))
                    Text(state.text)
                }
                is ModState.Providers -> {
                    Text(if (state.joining) "The streamer invited you to help with their stream. Sign in so their Cuebot knows it's you. Your account is only used to recognise you; Cuebot does not post or read anything with it."
                    else "This phone's sign-in has expired. Sign in with the same account as before.")
                    state.providers.forEach { p ->
                        OutlinedButton(onClick = { vm.signIn(state.target, p) }, modifier = Modifier.fillMaxWidth().testTag("provider-${p.id}")) { Text("Sign in with ${p.name}") }
                    }
                }
                is ModState.InBrowser -> {
                    Text("Finish signing in with ${state.provider} in the browser. You come back here when it's done.")
                    TextButton(onClick = vm::home) { Text("Cancel") }
                }
                is ModState.Problem -> {
                    Text(state.text, color = colors.bad, modifier = Modifier.testTag("mod-problem"))
                    state.retry?.let { retry -> Button(onClick = retry) { Text("Try again") } }
                }
                else -> Unit
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PortalScreen(vm: ModViewModel, portal: ModState.Portal) {
    val colors = LocalCuebotColors.current
    var menu by remember { mutableStateOf(false) }
    var failed by remember(portal) { mutableStateOf<String?>(null) }
    BackHandler { vm.home() }
    Column(Modifier.fillMaxSize()) {
        TopAppBar(
            title = { Text(portal.membership.name) },
            navigationIcon = { IconButton(onClick = vm::home) { Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Leave the portal") } },
            actions = {
                Box {
                    IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, contentDescription = "More") }
                    DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                        DropdownMenuItem(text = { Text("Sign out on this phone", color = colors.bad) }, onClick = { menu = false; vm.signOut() })
                    }
                }
            },
            colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground),
        )
        val reconnecting by portal.reconnecting.collectAsStateWithLifecycle()
        if (reconnecting) {
            Row(Modifier.fillMaxWidth().background(colors.card).padding(horizontal = 16.dp, vertical = 8.dp).testTag("portal-reconnecting"),
                verticalAlignment = Alignment.CenterVertically) {
                CircularProgressIndicator(Modifier.size(16.dp), strokeWidth = 2.dp)
                Spacer(Modifier.size(10.dp))
                Text("Reconnecting to the streamer's Cuebot…", style = MaterialTheme.typography.bodyMedium)
            }
        }
        val problem = failed ?: when {
            portal.js == null || portal.css == null -> "The streamer's Cuebot needs an update for the full mod portal. This phone stays signed in until then."
            !portalWebViewSupported() -> "This phone's Android System WebView is too old for the mod portal. Update it from the Play Store."
            else -> null
        }
        if (problem != null) {
            Text(problem, textAlign = TextAlign.Center, color = colors.muted, modifier = Modifier.fillMaxWidth().padding(32.dp).testTag("portal-unavailable"))
        } else {
            PortalWebView(portal, onSignOut = vm::signOut, onFailed = { failed = "The mod portal did not start: $it" }, modifier = Modifier.fillMaxSize().testTag("portal-web"))
        }
    }
}

@Composable
private fun Note(text: String, dismiss: () -> Unit) {
    val colors = LocalCuebotColors.current
    Card(colors = CardDefaults.cardColors(containerColor = colors.card), modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp).testTag("mod-note")) {
        Row(Modifier.padding(start = 14.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(text, modifier = Modifier.weight(1f))
            IconButton(onClick = dismiss) { Icon(Icons.Filled.Close, contentDescription = "Dismiss") }
        }
    }
}

@Composable
private fun Header(text: String) {
    Text(text.uppercase(), color = LocalCuebotColors.current.muted, style = MaterialTheme.typography.labelMedium,
        modifier = Modifier.padding(start = 16.dp, top = 24.dp, bottom = 8.dp))
}

@Composable
private fun Footer(text: String) {
    Text(text, color = LocalCuebotColors.current.muted, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
}
