package digital.techdaddy.cuebot.companion.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.material3.FilterChip
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp

/** One choice out of a few. With large text the choices become chips that wrap, so no word is split or cut off. */
@Composable
internal fun <T> ChoiceRow(choices: List<T>, selected: T, choose: (T) -> Unit, label: (T) -> String, tag: (T) -> String, modifier: Modifier = Modifier) {
    if (LocalDensity.current.fontScale >= 1.5f) {
        FlowRow(modifier.fillMaxWidth().selectableGroup(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            choices.forEach { FilterChip(selected = it == selected, onClick = { choose(it) }, label = { Text(label(it)) }, modifier = Modifier.testTag(tag(it))) }
        }
        return
    }
    SingleChoiceSegmentedButtonRow(modifier.fillMaxWidth()) {
        choices.forEachIndexed { i, choice ->
            SegmentedButton(
                selected = choice == selected, onClick = { choose(choice) },
                shape = SegmentedButtonDefaults.itemShape(i, choices.size),
                label = { Text(label(choice)) }, modifier = Modifier.testTag(tag(choice)),
            )
        }
    }
}
