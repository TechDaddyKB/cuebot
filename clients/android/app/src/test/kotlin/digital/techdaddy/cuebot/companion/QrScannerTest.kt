package digital.techdaddy.cuebot.companion

import digital.techdaddy.cuebot.companion.ui.settings.CodeGate
import digital.techdaddy.cuebot.companion.ui.settings.pickCode
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class QrScannerTest {
    private val pairing = { code: String -> code.startsWith("cuebot://pair") }

    @Test fun aPairingCodeWinsOverAnUnrelatedCodeBesideIt() {
        assertEquals("cuebot://pair?x=1", pickCode(listOf("https://example.com", "cuebot://pair?x=1"), pairing))
        assertEquals("https://example.com", pickCode(listOf("https://example.com"), pairing))   // still told it is the wrong code
        assertNull(pickCode(emptyList(), pairing))
    }

    @Test fun aCodeIsReportedOnceWhileInViewAndAgainWhenItComesBack() {
        var time = 0L
        val gate = CodeGate { time }
        assertTrue(gate.isNew("a"))
        repeat(10) { time += 500; assertFalse(gate.isNew("a")) }   // held in view for five seconds
        assertTrue(gate.isNew("b"))
        time += CodeGate.AGAIN_MS
        assertTrue(gate.isNew("b"))
    }
}
