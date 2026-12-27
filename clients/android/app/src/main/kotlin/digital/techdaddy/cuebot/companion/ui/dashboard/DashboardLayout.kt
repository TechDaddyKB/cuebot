package digital.techdaddy.cuebot.companion.ui.dashboard

import digital.techdaddy.cuebot.core.ActionSummary
import digital.techdaddy.cuebot.core.ConnectionInfo
import digital.techdaddy.cuebot.core.ConnectionState

internal fun dashboardColumns(width: Int, scale: Float, groups: Int) = when {
    scale >= 1.5f || width < 720 -> 1
    width >= 1100 && groups >= 3 -> 3
    else -> 2
}

internal fun actionColumns(width: Int, available: Int): Int {
    val preferred = when {
        width < 600 -> 2
        width < 840 -> 3
        else -> 4
    }
    return ((available + 8) / 152).coerceIn(1, preferred)
}

internal fun visibleConnections(entries: List<ConnectionInfo>, all: Boolean) =
    entries.filter { all || it.setUp != false }.sortedBy {
        when (it.state) {
            ConnectionState.Error -> 0
            ConnectionState.Connecting -> 1
            ConnectionState.Connected -> 2
            ConnectionState.Unknown -> 3
            ConnectionState.Disconnected -> 4
        }
    }

internal fun matchingActions(actions: List<ActionSummary>, query: String) = actions.filter {
    it.enabled && (it.name.contains(query.trim(), true) || it.group.contains(query.trim(), true))
}

internal fun numberInput(text: String, multiplier: Boolean): Double? =
    text.trim().replace(',', '.').toDoubleOrNull()?.takeIf { it.isFinite() && (!multiplier || it > 0) }
