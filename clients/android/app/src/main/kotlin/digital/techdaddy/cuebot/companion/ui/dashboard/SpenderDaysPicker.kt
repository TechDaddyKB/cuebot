package digital.techdaddy.cuebot.companion.ui.dashboard

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDefaults
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.DateRangePicker
import androidx.compose.material3.DateRangePickerState
import androidx.compose.material3.DisplayMode
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SelectableDates
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.material3.rememberDateRangePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.DialogWindowProvider
import androidx.core.view.WindowCompat
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.core.SpenderDays
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

/** The two ways to choose dates for the top spenders. */
enum class DateChoice(val title: String) {
    Since("Since date"), Range("Date range");

    companion object {
        fun of(days: SpenderDays) = if (days.to == null) Since else Range
    }
}

/** "Since 5 Dec 2026", "5 Dec 2026 – 12 Dec 2026", or "5 Dec 2026" for one day. */
internal fun SpenderDays.text(): String {
    val last = to ?: return "Since ${from.text()}"
    return if (last == from) from.text() else "${from.text()} – ${last.text()}"
}

// With no-break spaces, so a narrow card never splits a date over two lines.
private fun LocalDate.text(): String = format(DateTimeFormatter.ofPattern("d MMM yyyy")).replace(' ', '\u00A0')

// Material's calendar counts days as midnight UTC, wherever the phone is.
internal fun LocalDate.pickerMillis() = atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli()
internal fun pickerDate(millis: Long): LocalDate = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate()

@OptIn(ExperimentalMaterial3Api::class)
private class UntilToday(private val today: LocalDate) : SelectableDates {
    override fun isSelectableDate(utcTimeMillis: Long) = pickerDate(utcTimeMillis) <= today
    override fun isSelectableYear(year: Int) = year <= today.year
}

/** Below this height a month does not fit under its heading: typed dates come first, the calendar is one tap away. */
private const val CALENDAR_HEIGHT = 560

/**
 * Material's own calendar for [choice], opened on the dates shown [last] (at first the last seven days). Nothing changes
 * until Show; no day after today can be chosen.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SpenderDaysPicker(choice: DateChoice, last: SpenderDays?, onCancel: () -> Unit, onShow: (SpenderDays) -> Unit) {
    val today = remember { LocalDate.now() }
    val first = last ?: SpenderDays(today.minusDays(6), today)
    val window = LocalConfiguration.current
    val short = window.screenHeightDp < CALENDAR_HEIGHT
    val mode = if (short) DisplayMode.Input else DisplayMode.Picker
    val years = 2015..today.year
    val dates = remember(today) { UntilToday(today) }
    if (choice == DateChoice.Since) {
        val state = rememberDatePickerState(first.from.pickerMillis(), yearRange = years, initialDisplayMode = mode, selectableDates = dates)
        FollowHeight(short) { state.displayMode = mode }
        DatePickerDialog(
            onDismissRequest = onCancel,
            confirmButton = { ShowButton(state.selectedDateMillis != null) { state.selectedDateMillis?.let { onShow(SpenderDays(pickerDate(it))) } } },
            dismissButton = { TextButton(onClick = onCancel) { Text("Cancel") } },
        ) {
            DatePicker(state, Modifier.verticalScroll(rememberScrollState()).testTag("date-picker"), title = { PickerTitle(choice) },
                headline = { Headline(state.selectedDateMillis?.let { pickerDate(it).text() } ?: "Choose a date.") })
        }
        return
    }
    val state = rememberDateRangePickerState(first.from.pickerMillis(), (first.to ?: today).pickerMillis(), yearRange = years, initialDisplayMode = mode, selectableDates = dates)
    FollowHeight(short) { state.displayMode = mode }
    val from = state.selectedStartDateMillis
    val to = state.selectedEndDateMillis
    val show = @Composable { ShowButton(from != null && to != null) { if (from != null && to != null) onShow(SpenderDays(pickerDate(from), pickerDate(to))) } }
    if (window.screenWidthDp >= 600 && !short) {
        DatePickerDialog(onDismissRequest = onCancel, confirmButton = show, dismissButton = { TextButton(onClick = onCancel) { Text("Cancel") } }) {
            RangePicker(state, Modifier.weight(1f, fill = false), title = { PickerTitle(choice) })
        }
    } else Dialog(onDismissRequest = onCancel, properties = DialogProperties(usePlatformDefaultWidth = false, decorFitsSystemWindows = false)) {
        val container = DatePickerDefaults.colors().containerColor
        val view = LocalView.current
        SideEffect {   // a dialog has its own window: without this the status bar icons stay white on the light theme
            (view.parent as? DialogWindowProvider)?.window?.let {
                val light = container.luminance() > 0.5f
                WindowCompat.getInsetsController(it, view).apply { isAppearanceLightStatusBars = light; isAppearanceLightNavigationBars = light }
            }
        }
        Surface(Modifier.fillMaxSize(), color = container) {
            Column(Modifier.safeDrawingPadding()) {
                Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    TextButton(onClick = onCancel) { Text("Cancel") }
                    Text(choice.title, Modifier.weight(1f).semantics { heading() }, textAlign = TextAlign.Center, style = MaterialTheme.typography.titleMedium)
                    show()
                }
                RangePicker(state, Modifier.weight(1f), title = null)
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun RangePicker(state: DateRangePickerState, modifier: Modifier, title: (@Composable () -> Unit)?) {
    Column(modifier) {
        // The calendar scrolls through the months by itself; the typed dates need it when the keyboard is open.
        val scroll = if (state.displayMode == DisplayMode.Input) Modifier.verticalScroll(rememberScrollState()) else Modifier
        DateRangePicker(state, Modifier.weight(1f, fill = false).then(scroll).testTag("date-picker"), title = title,
            headline = { Headline(rangeText(state)) },
            // The theme's own colour for the days between the two is the dialog's background: they would not stand out.
            colors = DatePickerDefaults.colors(dayInSelectionRangeContainerColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.28f)))
        if (state.selectedStartDateMillis != null && state.selectedEndDateMillis == null) Text(
            "Choose an end date.", Modifier.padding(horizontal = 24.dp, vertical = 8.dp).semantics { liveRegion = LiveRegionMode.Polite },
            color = LocalCuebotColors.current.muted,
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
private fun rangeText(state: DateRangePickerState): String {
    val from = state.selectedStartDateMillis?.let { pickerDate(it) } ?: return "Choose the first date."
    val to = state.selectedEndDateMillis?.let { pickerDate(it) } ?: return "${from.text()} –"
    return SpenderDays(from, to).text()
}

@Composable
private fun Headline(text: String) = Text(text, Modifier.padding(start = 24.dp, end = 12.dp, bottom = 12.dp), style = MaterialTheme.typography.titleMedium)

@Composable
private fun PickerTitle(choice: DateChoice) = Text(choice.title, Modifier.padding(PaddingValues(start = 24.dp, end = 12.dp, top = 16.dp)))

@Composable
private fun ShowButton(enabled: Boolean, onClick: () -> Unit) =
    TextButton(onClick = onClick, enabled = enabled, modifier = Modifier.testTag("show-dates")) { Text("Show") }

/** Turning the phone changes what fits; otherwise the way of choosing stays as the person set it. */
@Composable
private fun FollowHeight(short: Boolean, change: () -> Unit) {
    var was by rememberSaveable { mutableStateOf(short) }
    LaunchedEffect(short) {
        if (was != short) change()
        was = short
    }
}
