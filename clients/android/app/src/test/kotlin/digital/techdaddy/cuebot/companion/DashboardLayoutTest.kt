package digital.techdaddy.cuebot.companion

import digital.techdaddy.cuebot.companion.ui.dashboard.actionColumns
import digital.techdaddy.cuebot.companion.ui.dashboard.dashboardColumns
import digital.techdaddy.cuebot.companion.ui.dashboard.matchingActions
import digital.techdaddy.cuebot.companion.ui.dashboard.numberInput
import digital.techdaddy.cuebot.companion.ui.dashboard.visibleConnections
import digital.techdaddy.cuebot.core.ActionSummary
import digital.techdaddy.cuebot.core.ConnectionInfo
import digital.techdaddy.cuebot.core.ConnectionState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class DashboardLayoutTest {
    @Test fun columnsFollowContentWidthAndTextScale() {
        assertEquals(listOf(1, 2, 2, 3), listOf(719, 720, 1099, 1100).map { dashboardColumns(it, 1f, 3) })
        assertEquals(2, dashboardColumns(1200, 1f, 2))
        assertEquals(1, dashboardColumns(1200, 2f, 4))
        assertEquals(1, actionColumns(350, 295))
        assertEquals(2, actionColumns(350, 296))
        assertEquals(3, actionColumns(720, 650))
        assertEquals(4, actionColumns(840, 780))
    }

    @Test fun connectionGroupsAreStableAndOnlyExplicitFalseIsHidden() {
        val list = listOf(ConnectionInfo("a", ConnectionState.Disconnected, setUp = true),
            ConnectionInfo("b", ConnectionState.Connected), ConnectionInfo("c", ConnectionState.Error),
            ConnectionInfo("d", ConnectionState.Connecting), ConnectionInfo("e", ConnectionState.Connected),
            ConnectionInfo("f", ConnectionState.Unknown, setUp = false))
        assertEquals(listOf("c","d","b","e","a"), visibleConnections(list, false).map { it.name })
        assertEquals(listOf("c","d","b","e","f","a"), visibleConnections(list, true).map { it.name })
    }

    @Test fun numbersAndSearch() {
        assertEquals(-0.5, numberInput("-0,5", false))
        listOf("0", "-1", "NaN", "1e555", "").forEach { assertNull(numberInput(it, true)) }
        val actions = listOf(ActionSummary("a","Start","Music"), ActionSummary("b","Start","Video"),
            ActionSummary("c","Start","Music",false))
        assertEquals(actions.take(2), matchingActions(actions, "star"))
        assertEquals(actions.take(1), matchingActions(actions, " MUSIC "))
        assertEquals(emptyList<ActionSummary>(), matchingActions(actions, "end"))
    }
}
