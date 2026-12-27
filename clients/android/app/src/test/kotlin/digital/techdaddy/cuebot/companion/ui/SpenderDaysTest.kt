package digital.techdaddy.cuebot.companion.ui

import digital.techdaddy.cuebot.companion.ui.dashboard.pickerDate
import digital.techdaddy.cuebot.companion.ui.dashboard.pickerMillis
import digital.techdaddy.cuebot.companion.ui.dashboard.text
import digital.techdaddy.cuebot.core.SpenderDays
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Test
import java.time.LocalDate
import java.util.Locale
import java.util.TimeZone

class SpenderDaysTest {
    private val locale = Locale.getDefault()
    private val zone = TimeZone.getDefault()
    @Before fun setUp() = Locale.setDefault(Locale.US)
    @After fun tearDown() { Locale.setDefault(locale); TimeZone.setDefault(zone) }

    @Test fun saysTheChosenDates() {
        val from = LocalDate.of(2026, 12, 5)
        fun shown(days: SpenderDays) = days.text().replace('\u00A0', ' ')
        assertEquals("Since 5 Dec 2026", shown(SpenderDays(from)))
        assertEquals("5 Dec 2026 – 12 Dec 2026", shown(SpenderDays(from, from.plusDays(7))))
        assertEquals("5 Dec 2026", shown(SpenderDays(from, from)))
        // The only places a narrow card may break the line are around the dash.
        assertEquals(2, SpenderDays(from, from.plusDays(7)).text().count { it == ' ' })
    }

    /** Material counts in midnights UTC: the day chosen must come back as that day wherever the phone is. */
    @Test fun theDayDoesNotShiftWithTheTimeZone() {
        val day = LocalDate.of(2026, 3, 29)
        for (id in listOf("Pacific/Kiritimati", "Pacific/Pago_Pago", "Europe/Amsterdam", "America/Chicago")) {
            TimeZone.setDefault(TimeZone.getTimeZone(id))
            assertEquals(id, day, pickerDate(day.pickerMillis()))
            assertEquals(id, 1_774_742_400_000, day.pickerMillis())
        }
    }
}
