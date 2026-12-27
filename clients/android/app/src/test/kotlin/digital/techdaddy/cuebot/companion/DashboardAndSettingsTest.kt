package digital.techdaddy.cuebot.companion

import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.json
import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.event
import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.sse
import digital.techdaddy.cuebot.companion.FakeCuebot.Companion.sseLater
import digital.techdaddy.cuebot.companion.ui.dashboard.DashboardViewModel
import digital.techdaddy.cuebot.companion.ui.settings.SettingsViewModel
import digital.techdaddy.cuebot.companion.ui.theme.Appearance
import digital.techdaddy.cuebot.companion.ui.MENU_PINNED_KEY
import digital.techdaddy.cuebot.core.ActionSummary
import digital.techdaddy.cuebot.core.EventsCardSettings
import digital.techdaddy.cuebot.core.FeedGroup
import digital.techdaddy.cuebot.core.ProfileSwitch
import digital.techdaddy.cuebot.core.SpenderDays
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import java.time.LocalDate
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger

class DashboardViewModelTest {
    @get:Rule val cuebot = FakeCuebot()

    private fun board(revision: Int, points: Int = 12) = json("""{"instanceId":"inst-1","revision":$revision,
        "subathon":{"timers":[{"id":"main","name":"Subathon","state":"running","remaining":600,"endsAt":${System.currentTimeMillis() + 600_000}}],
        "goals":[{"id":"subgoal","name":"Sub goal","points":$points,"steps":[{"name":"Emote","points":10}]}]},
        "feed":[{"platform":"Twitch","kind":"Cheer","user":"ann","isTest":true}]}""")

    private fun viewModel() = cuebot.viewModel { DashboardViewModel(cuebot.connection, cuebot.store, cuebot.foreground) }

    @Test fun loadsAndFollowsDashboardChanged() {
        val fetches = AtomicInteger()
        cuebot.route("GET /api/v1/dashboard") { if (fetches.incrementAndGet() == 1) board(1) else board(2, points = 17) }
        cuebot.route("GET /api/v1/events", sse("event: dashboard.changed\ndata: {\"type\":\"dashboard.changed\",\"args\":{\"revision\":2}}\n\n"))
        val vm = viewModel()
        cuebot.pair()
        eventually("revision 2") { vm.state.value.dashboard?.revision == 2L }
        assertEquals(17.0, vm.state.value.dashboard!!.subathon.goals.single().points, 0.0)
        assertTrue(vm.state.value.dashboard!!.feed.single().isTest)
        val stream = cuebot.requests.first { it.url.encodedPath == "/api/v1/events" }
        assertEquals("dashboard.changed,actions.changed,profiles.changed", stream.url.queryParameter("types"))
    }

    private fun profilesJson(open: String) = json("""{"current":{"id":"$open","name":"${if (open == "main") "Kitsune" else "Night Owl"}","color":"#8B5CF6","open":true},
        "profiles":[{"id":"main","name":"Kitsune","color":"#8B5CF6","open":${open == "main"}},{"id":"night-owl","name":"Night Owl","color":"#EC4899","open":${open == "night-owl"}}],
        "live":[],"switching":false}""")

    @Test fun showsTheProfileAndSwitchesUntilCuebotIsBackOnIt(): Unit = runBlocking {
        var open = "main"
        cuebot.route("GET /api/v1/dashboard", board(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("GET /api/v1/profiles") { profilesJson(open) }
        val live = AtomicInteger()
        cuebot.route("POST /api/v1/profiles/night-owl/activate") { r ->
            if (!r.body!!.utf8().contains("true") && live.incrementAndGet() == 1) json("""{"error":"Live on Twitch; send force true to switch anyway"}""", 409)
            else json("""{"result":"switching"}""")
        }
        val vm = viewModel()
        cuebot.pair()
        eventually("profiles") { vm.state.value.profiles?.current?.name == "Kitsune" }
        assertTrue(vm.state.value.showsProfiles)
        val owl = vm.state.value.profiles!!.profiles.single { it.id == "night-owl" }

        assertTrue(vm.switchProfile(owl).getOrThrow() is ProfileSwitch.Live)
        assertNull(vm.state.value.switchingTo)
        assertEquals(ProfileSwitch.Switching, vm.switchProfile(owl, force = true).getOrThrow())
        assertEquals("night-owl", vm.state.value.switchingTo?.id)

        open = "night-owl"   // Cuebot is back, on the other profile
        vm.refresh()
        eventually("switched") { vm.state.value.switchingTo == null && vm.state.value.profiles?.current?.id == "night-owl" }
    }

    private fun spending(revision: Int, canPick: Boolean = true) = json("""{"instanceId":"inst-1","revision":$revision,
        "topSpenders":{"currency":"USD","canPickDays":$canPick,"periods":{"stream":{"all":{"total":0,"spenders":[]}}}}}""")
    private fun spenders(total: String) = json("""{"platforms":{"all":{"total":1,"formattedTotal":"$total","spenders":[]}}}""")
    private val march = SpenderDays(LocalDate.of(2026, 3, 2), LocalDate.of(2026, 3, 4))
    private fun DashboardViewModel.total() = state.value.picked?.boards?.get("all")?.formattedTotal

    @Test fun pickedDaysLoadAndFollowTheDashboard() {
        val boards = AtomicInteger()
        cuebot.route("GET /api/v1/dashboard") { spending(boards.incrementAndGet()) }
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        val asked = AtomicInteger()
        cuebot.route("GET /api/v1/spenders") { if (asked.incrementAndGet() == 3) json("boom", 500) else spenders("$${asked.get()}") }
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        assertEquals(0, asked.get())   // a fixed period asks for nothing more
        vm.pickDays(march)
        eventually("the picked days") { vm.total() == "$1" }
        assertEquals("from=2026-03-02&to=2026-03-04&limit=10", cuebot.requests.last { it.url.encodedPath == "/api/v1/spenders" }.url.query)
        vm.refresh()
        eventually("counted again") { vm.total() == "$2" }
        vm.refresh()   // this one fails: the list on screen stays
        eventually("asked a third time") { vm.state.value.picked!!.failed }
        assertEquals("$2", vm.total())
        vm.pickDays(march)   // Try again
        assertEquals("$2", vm.total())
        eventually("worked again") { vm.total() == "$4" && !vm.state.value.picked!!.failed }
        vm.pickDays(null)
        assertNull(vm.state.value.picked)
        vm.refresh()
        eventually("refreshed") { boards.get() == 4 && !vm.state.value.refreshing }
        assertEquals(4, asked.get())
        assertEquals(march, vm.state.value.lastRange)   // where the calendar opens next time
        assertNull(vm.state.value.lastSince)
    }

    @Test fun aLateAnswerForOtherDaysIsDropped() {
        cuebot.route("GET /api/v1/dashboard", spending(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        val slow = CountDownLatch(1)
        val answered = CountDownLatch(1)
        cuebot.route("GET /api/v1/spenders") { r ->
            if (r.url.queryParameter("to") != null) { check(slow.await(5, TimeUnit.SECONDS)); answered.countDown(); spenders("$1") } else spenders("$2")
        }
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        vm.pickDays(march)
        eventually("asked for the range") { cuebot.requested("GET /api/v1/spenders") == 1 }
        vm.pickDays(SpenderDays(march.from))
        eventually("since the day") { vm.total() == "$2" }
        slow.countDown()
        assertTrue(answered.await(5, TimeUnit.SECONDS))
        Thread.sleep(200)
        assertEquals("$2", vm.total())
        assertEquals(SpenderDays(march.from), vm.state.value.picked!!.days)
    }

    @Test fun pickedDaysThatFailCanBeTriedAgain() {
        cuebot.route("GET /api/v1/dashboard", spending(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("GET /api/v1/spenders", json("boom", 500))
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        vm.pickDays(march)
        eventually("failed") { vm.state.value.picked!!.failed }
        cuebot.route("GET /api/v1/spenders", spenders("$5"))
        vm.pickDays(march)
        eventually("worked") { vm.total() == "$5" && !vm.state.value.picked!!.failed }
    }

    @Test fun aCuebotThatCannotPickDaysGoesBackToTheFixedPeriods() {
        var can = true
        cuebot.route("GET /api/v1/dashboard") { spending(1, can) }
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("GET /api/v1/spenders", spenders("$5"))
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        vm.pickDays(march)
        eventually("picked") { vm.total() == "$5" }
        can = false
        vm.refresh()
        eventually("fixed periods") { vm.state.value.picked == null }
    }

    @Test fun oneProfileOrNoneShowsNoProfileRow() {
        cuebot.route("GET /api/v1/dashboard", board(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("GET /api/v1/profiles", json("""{"error":"Profiles are not available"}""", 503))
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        assertNull(vm.state.value.profiles)
        assertTrue(!vm.state.value.showsProfiles)
    }

    @Test fun anOlderCuebotSaysUpdate() {
        cuebot.route("GET /api/v1/dashboard", json("", 404))
        val vm = viewModel()
        cuebot.pair()
        eventually("too old") { vm.state.value.tooOld }
        Thread.sleep(200)
        assertEquals(0, cuebot.requested("GET /api/v1/events"))
    }

    @Test fun controlsApplyTheReply() {
        cuebot.route("GET /api/v1/dashboard", board(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("POST /api/v1/goals/subgoal/points", json("""{"timers":[],"goals":[{"id":"subgoal","name":"Sub goal","points":22,"steps":[]}]}"""))
        cuebot.route("POST /api/v1/subathon/main/time", json("boom", 500))
        val vm = viewModel()
        cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        val goal = vm.state.value.dashboard!!.subathon.goals.single()
        val timer = vm.state.value.dashboard!!.subathon.timers.single()
        vm.addPoints(goal, 10.0)
        eventually("points") { vm.state.value.dashboard!!.subathon.goals.single().points == 22.0 }
        assertEquals("""{"add":10.0}""", cuebot.requests.last { it.url.encodedPath.endsWith("/points") }.body?.utf8())
        vm.addTime(timer, 300.0)
        eventually("control error") { vm.state.value.controlError?.contains("500") == true }
    }

    @Test fun pinnedActionsAreKeptPerCuebot() = runBlocking {
        cuebot.route("GET /api/v1/dashboard", board(1))
        cuebot.route("GET /api/v1/events", sse(": hi\n\n"))
        cuebot.route("GET /api/v1/actions", json("""{"actions":[{"id":"a1","name":"Phone test","group":"","enabled":true}],"count":1}"""))
        cuebot.route("POST /api/v1/actions/a1/run", MockAccepted)
        val vm = viewModel()
        val entry = cuebot.pair()
        eventually("loaded") { vm.state.value.dashboard != null }
        vm.fetchActions()
        eventually("actions") { vm.state.value.available.isNotEmpty() }
        vm.toggle(ActionSummary("a1", "Phone test"))
        vm.setAskFirst("a1", true)
        assertTrue(cuebot.store["quickActions.${entry.id}"]!!.contains("\"askFirst\":true"))
        assertEquals(DashboardViewModel.RunResult.Started, vm.run(vm.state.value.pinned.single()))
        cuebot.route("POST /api/v1/actions/a1/run", json("", 404))
        assertEquals(DashboardViewModel.RunResult.Failed("Phone test no longer exists in Cuebot."), vm.run(vm.state.value.pinned.single()))
    }

    @Test fun pinnedActionsFollowRenamesAndDeletionsAndNewProfilesShowWhileOpen() {
        cuebot.route("GET /api/v1/dashboard", board(1))
        val lists = AtomicInteger()
        cuebot.route("GET /api/v1/actions") {
            if (lists.getAndIncrement() == 0) json("""{"actions":[{"id":"a1","name":"Hype"},{"id":"a2","name":"Raid"}],"revision":0}""")
            else json("""{"actions":[{"id":"a1","name":"Big hype"}],"revision":2}""")   // a1 renamed, a2 deleted
        }
        val profileLists = AtomicInteger()
        cuebot.route("GET /api/v1/profiles") {
            val third = if (profileLists.getAndIncrement() == 0) "" else """,{"id":"early-bird","name":"Early Bird","color":"#06B6D4","open":false}"""
            json("""{"current":{"id":"main","name":"Kitsune","open":true},"profiles":[{"id":"main","name":"Kitsune","open":true},
                {"id":"night-owl","name":"Night Owl","open":false}$third],"live":[],"switching":false,"revision":1}""")
        }
        cuebot.route("GET /api/v1/events", sseLater(event("actions.changed") + event("profiles.changed")))
        val entry = cuebot.pair()
        // a3 is pinned but not listed: it may be another profile's, so it stays.
        cuebot.store.put("quickActions.${entry.id}", """[{"id":"a1","name":"Hype"},{"id":"a2","name":"Raid"},{"id":"a3","name":"Other profile"}]""")
        val vm = viewModel()
        eventually("renamed and deleted") { vm.state.value.pinned.map { it.name } == listOf("Big hype", "Other profile") }
        assertTrue(cuebot.store["quickActions.${entry.id}"]!!.contains("Big hype"))
        eventually("new profile") { vm.state.value.profiles?.profiles?.size == 3 }
    }

    private companion object {
        val MockAccepted = json("", 202)
    }
}

class SettingsViewModelTest {
    @get:Rule val cuebot = FakeCuebot()
    private val vm by lazy { cuebot.viewModel { SettingsViewModel(cuebot.paired, cuebot.connection, cuebot.store) } }

    @Test fun pairsFromALinkOrExplainsWhy() {
        assertEquals("That is not a Cuebot pairing code.", vm.pair("https://example.com"))
        assertEquals("The pairing code has no token.", vm.pair("cuebot://pair?host=pc"))
        assertNull(vm.pair("cuebot://pair?v=1&name=PC&host=192.168.1.20&token=t&deckToken=d"))
        assertEquals("PC", cuebot.paired.state.value.active?.name)
        assertEquals("d", cuebot.paired.activeEndpoint()?.deckToken)
    }

    @Test fun checksTypedDetails() {
        assertEquals("The ports must be numbers between 1 and 65535.", vm.pairManually("pc", "0", "7474", "t", "", ""))
        assertEquals("Enter the API token Cuebot shows.", vm.pairManually("pc", "7475", "7474", " ", "", ""))
        assertNull(vm.pairManually(" pc.local ", "7475", "7474", "tok", "", ""))
        val e = cuebot.paired.activeEndpoint()!!
        assertTrue(e.host == "pc.local" && e.name == "Cuebot" && e.deckToken == null)
        assertNull(vm.pairManually("cuebot://pair?host=other&token=x", "", "", "", "", ""))
        assertEquals("other", cuebot.paired.activeEndpoint()?.host)
    }

    @Test fun remembersTheAppearance() {
        assertEquals(Appearance.System, vm.appearance(cuebot.store.values.value))
        vm.setAppearance(Appearance.Dark)
        assertEquals("dark", cuebot.store[Appearance.STORAGE_KEY])
        assertEquals(Appearance.Dark, vm.appearance(cuebot.store.values.value))
    }

    @Test fun remembersTheEventsCardAndTheMenuPerDevice() {
        val values = { cuebot.store.values.value }
        assertTrue(vm.eventsCard(values()).visible)
        assertEquals(FeedGroup.defaults, vm.eventsCard(values()).groups)
        vm.setEventGroup(FeedGroup.Redemptions, true)
        vm.setEventGroup(FeedGroup.Follows, false)
        assertEquals(FeedGroup.defaults + FeedGroup.Redemptions - FeedGroup.Follows, vm.eventsCard(values()).groups)
        vm.setEventsCardVisible(false)
        assertEquals("false", cuebot.store[EventsCardSettings.VISIBLE_KEY])
        assertEquals(false, vm.eventsCard(values()).visible)

        assertEquals(false, vm.menuPinned(values()))
        vm.setMenuPinned(true)
        assertEquals("true", cuebot.store[MENU_PINNED_KEY])
        assertTrue(vm.menuPinned(values()))
    }
}
