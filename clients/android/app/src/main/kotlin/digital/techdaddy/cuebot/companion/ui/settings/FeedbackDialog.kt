package digital.techdaddy.cuebot.companion.ui.settings

import digital.techdaddy.cuebot.companion.ui.DialogBarIcons
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.Alignment
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.Icons
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.Box
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.Scaffold
import androidx.compose.material3.IconButton
import androidx.compose.material3.Icon
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.DialogProperties
import digital.techdaddy.cuebot.companion.ui.ChoiceRow
import digital.techdaddy.cuebot.companion.data.FeedbackDevice
import digital.techdaddy.cuebot.companion.data.FeedbackKind
import digital.techdaddy.cuebot.companion.data.FeedbackResult
import digital.techdaddy.cuebot.companion.data.FeedbackText
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import kotlinx.coroutines.launch

/** Send feedback: what the user writes and the listed app facts become a public GitHub issue, after they tap Send. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun FeedbackDialog(vm: SettingsViewModel, close: () -> Unit) {
    val colors = LocalCuebotColors.current
    val androidContext = LocalContext.current
    val uri = LocalUriHandler.current
    val scope = rememberCoroutineScope()
    var kind by rememberSaveable { mutableStateOf(FeedbackKind.Problem) }
    var title by rememberSaveable { mutableStateOf("") }
    var details by rememberSaveable { mutableStateOf("") }
    var sending by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var sent by remember { mutableStateOf<FeedbackResult.Sent?>(null) }
    val context = remember { vm.feedbackContext(FeedbackDevice.of(androidContext)) }

    sent?.let { issue ->
        AlertDialog(
            onDismissRequest = close,
            title = { Text("Thanks for the feedback") },
            text = { Text("It was posted as issue #${issue.number}.", modifier = Modifier.testTag("feedback-sent")) },
            confirmButton = { TextButton(onClick = close) { Text("Done") } },
            dismissButton = { TextButton(onClick = { uri.openUri(issue.url) }) { Text("View issue") } },
        )
        return
    }

    val form: @Composable (Modifier) -> Unit = { modifier ->
        Column(modifier.verticalScroll(rememberScrollState()).testTag("feedback-form"), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            ChoiceRow(FeedbackKind.entries, kind, { kind = it }, { it.label }, { "feedback-kind-${it.wire}" })
            OutlinedTextField(
                title, { title = it.take(FeedbackText.MAX_TITLE - 20) }, singleLine = true, label = { Text("Short summary") },
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
                modifier = Modifier.fillMaxWidth().testTag("feedback-title"),
            )
            OutlinedTextField(
                details, { details = it.take(FeedbackText.MAX_DETAILS) }, minLines = 4, maxLines = 8, label = { Text(kind.prompt) },
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
                modifier = Modifier.fillMaxWidth().testTag("feedback-details"),
            )
            Text(
                "This is posted publicly on Cuebot's GitHub issues. Links, email addresses, IP addresses and tokens we recognize are removed, but check your message and don't include personal or private details.",
                style = MaterialTheme.typography.bodySmall,
            )
            Text("Also included:", style = MaterialTheme.typography.labelMedium, color = colors.muted)
            Text(
                context.rows().joinToString("\n") { (name, value) -> "$name: $value" },
                style = MaterialTheme.typography.bodySmall, color = colors.muted, modifier = Modifier.testTag("feedback-included"),
            )
            error?.let {
                Text(it, color = colors.bad, style = MaterialTheme.typography.bodySmall,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }.testTag("feedback-error"))
            }
        }
    }
    val send: @Composable () -> Unit = {
        TextButton(
            enabled = !sending && title.trim().length >= 3 && details.isNotBlank(),
            modifier = Modifier.testTag("feedback-send"),
            onClick = {
                sending = true
                error = null
                scope.launch {
                    when (val result = vm.sendFeedback(kind, title, details, context)) {
                        is FeedbackResult.Sent -> sent = result
                        is FeedbackResult.Failed -> error = result.message
                    }
                    sending = false
                }
            },
        ) { if (sending) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp) else Text("Send publicly") }
    }
    if (LocalConfiguration.current.screenHeightDp < 480) {
        // Sideways on a phone the keyboard leaves room for one field: the whole screen, with Send at the top beside the title.
        Dialog(onDismissRequest = { if (!sending) close() }, properties = DialogProperties(usePlatformDefaultWidth = false, decorFitsSystemWindows = false)) {
            DialogBarIcons()
            Scaffold(
                containerColor = colors.ground, contentColor = colors.text,
                topBar = {
                    TopAppBar(
                        title = { Text("Send feedback") }, expandedHeight = 48.dp,
                        navigationIcon = { IconButton(enabled = !sending, onClick = close) { Icon(Icons.Filled.Close, contentDescription = "Cancel") } },
                        actions = { send() },
                        colors = TopAppBarDefaults.topAppBarColors(containerColor = colors.ground),
                    )
                },
            ) { padding ->
                Box(Modifier.fillMaxSize().padding(padding).consumeWindowInsets(padding).imePadding(), contentAlignment = Alignment.TopCenter) {
                    form(Modifier.widthIn(max = 640.dp).padding(horizontal = 16.dp))
                }
            }
        }
        return
    }
    AlertDialog(
        onDismissRequest = { if (!sending) close() },
        // The long form shrinks above the keyboard, so Send and Cancel stay in reach while typing.
        modifier = Modifier.imePadding(),
        properties = DialogProperties(decorFitsSystemWindows = false),
        title = { Text("Send feedback") },
        text = { form(Modifier) },
        confirmButton = send,
        dismissButton = { TextButton(enabled = !sending, onClick = close) { Text("Cancel") } },
    )
}
