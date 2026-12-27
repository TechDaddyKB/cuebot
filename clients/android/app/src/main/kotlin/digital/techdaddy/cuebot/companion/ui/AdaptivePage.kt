package digital.techdaddy.cuebot.companion.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.SideEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.DialogWindowProvider
import androidx.core.view.WindowCompat
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors

internal fun margin(width: Dp) = when {
    width >= 840.dp -> 20.dp
    width >= 600.dp -> 16.dp
    else -> 12.dp
}

/** A single scroll surface for two related sections. Short setup sheets can split earlier. */
@Composable
internal fun AdaptivePage(
    narrow: Dp, wide: Dp, modifier: Modifier = Modifier, setup: Boolean = false, split: Boolean = true, scanner: Boolean = false,
    first: @Composable (height: Dp, divided: Boolean) -> Unit,
    second: @Composable (divided: Boolean) -> Unit,
) {
    BoxWithConstraints(Modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        val short = maxHeight < 480.dp
        val divided = split && LocalDensity.current.fontScale < 1.5f &&
            (maxWidth >= 840.dp || setup && short && maxWidth >= (if (scanner) 520.dp else 720.dp))
        val gap = Arrangement.spacedBy(12.dp)
        Column(
            modifier.widthIn(max = if (divided) wide else narrow).fillMaxSize()
                .verticalScroll(rememberScrollState()).padding(margin(maxWidth)),
            verticalArrangement = if (setup && !short) Arrangement.Center else Arrangement.Top,
        ) {
            if (divided) {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = gap) {
                    Column(Modifier.weight(1f), verticalArrangement = gap) { first(this@BoxWithConstraints.maxHeight, true) }
                    Column(Modifier.weight(1f), verticalArrangement = gap) { second(true) }
                }
            } else {
                Column(Modifier.fillMaxWidth(), verticalArrangement = if (setup) gap else Arrangement.Top) {
                    first(this@BoxWithConstraints.maxHeight, false)
                    second(false)
                }
            }
        }
    }
}

/** A full-screen page is a window of its own: its status and navigation icons follow the app's light or dark too. */
@Composable
internal fun DialogBarIcons() {
    val view = LocalView.current
    val dark = LocalCuebotColors.current.isDark
    SideEffect {
        val window = (view.parent as? DialogWindowProvider)?.window ?: return@SideEffect
        WindowCompat.getInsetsController(window, view).run {
            isAppearanceLightStatusBars = !dark
            isAppearanceLightNavigationBars = !dark
        }
    }
}
