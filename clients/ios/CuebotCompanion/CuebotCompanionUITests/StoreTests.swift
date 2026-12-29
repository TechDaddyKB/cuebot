import CuebotKit
import XCTest

@MainActor
final class StoreTests: XCTestCase {
    private let snapshot = #"{"platforms":["Twitch","Kick"],"sendablePlatforms":["Twitch","Kick"],"botPlatforms":["Kick"]}"#

    private func client(_ server: FakeProfilesCuebot) -> CuebotClient {
        CuebotClient(endpoint: CuebotEndpoint(host: "127.0.0.1", apiPort: Int(server.port), httpPort: Int(server.port), token: "fake"))
    }

    private func request(_ server: FakeProfilesCuebot) async throws -> Data {
        for _ in 0..<500 {
            if let data = server.pendingRequest { return data }
            try await Task.sleep(for: .milliseconds(20))
        }
        throw URLError(.timedOut)
    }

    func testLosingBotNeverBroadensDestination() async throws {
        let server = try FakeProfilesCuebot(chat: snapshot)
        let store = ChatStore()
        defer { store.stop(); server.stop() }
        await store.load(client: client(server), computer: "A")
        store.sendTo = "Kick"
        store.sendAs = .bot
        server.setChat(#"{"sendablePlatforms":["Kick","Twitch"]}"#)
        await store.refresh()
        XCTAssertEqual(store.sendTo, "Kick")
        XCTAssertEqual(store.sendAs, .broadcaster)
        store.draft = "draft"
        store.sendAs = .bot
        await store.refresh()
        XCTAssertEqual(store.sendAs, .bot)
        XCTAssertNotNil(store.sendProblem)
        server.setChat(nil)
        await store.load(client: client(server), computer: "B")
        XCTAssertTrue(store.platforms.isEmpty && store.sendablePlatforms.isEmpty && store.botPlatforms.isEmpty)
        XCTAssertFalse(store.sendersKnown)
        XCTAssertNotNil(store.sendProblem)
        server.setChat("{}")
        await store.load(client: client(server), computer: "B")
        XCTAssertNil(store.sendProblem)
    }

    func testAcceptedDraftAndOutboundDestination() async throws {
        let server = try FakeProfilesCuebot(chat: snapshot)
        let store = ChatStore()
        defer { store.stop(); server.stop() }
        let a = client(server)
        for mode in ["switch", "reload", "edited"] {
            await store.load(client: a, computer: "A")
            store.sendTo = "Kick"
            store.sendAs = .bot
            store.draft = "Hello"
            let send = Task { await store.send("Hello") }
            let data = try await request(server)
            let body = try JSONDecoder().decode([String: String].self, from: data)
            XCTAssertEqual(body, ["platform": "Kick", "as": "bot", "text": "Hello"])
            if mode == "edited" { store.draft = "changed"; store.draft = "Hello" }
            if mode == "switch" {
                await store.load(client: client(server), computer: "B")
                store.draft = "other"
            } else { await store.load(client: a, computer: "A") }
            server.finish(200, #"{"platforms":["Kick"]}"#)
            let accepted = await send.value
            XCTAssertTrue(accepted)
            if mode == "switch" {
                XCTAssertEqual(store.draft, "other")
                await store.load(client: a, computer: "A")
            }
            XCTAssertEqual(store.draft, mode == "edited" ? "Hello" : "")
        }
    }

    func testLateTimerResultAndErrorAreIgnored() async throws {
        let server = try FakeProfilesCuebot()
        let store = DashboardStore()
        defer { store.stop(); server.stop() }
        let timer = try JSONDecoder().decode(SubathonTimer.self, from: Data(#"{"id":"live"}"#.utf8))
        for code in [200, 503] {
            await store.load(client: client(server))
            let change = Task { await store.addTime(timer, seconds: 60) }
            _ = try await request(server)
            await store.load(client: client(server))
            server.finish(code, #"{"timers":[{"id":"live"}]}"#)
            await change.value
            XCTAssertEqual(store.dashboard?.subathon.timers.count, 0)
            XCTAssertNil(store.controlError)
            XCTAssertNil(store.failedControl)
        }
    }

    func testStalledDeckCanReturnToChooser() throws {
        let server = try FakeProfilesCuebot()
        defer { server.stop() }
        server.setDecks(#"[{"id":"slow","name":"Slow","enabled":true},{"id":"other","name":"Other","enabled":true}]"#)
        let app = XCUIApplication()
        let link = "cuebot://pair?v=1&name=Fake&host=127.0.0.1&api=\(server.port)&http=\(server.port)&token=fake"
        app.launchArguments = ["-resetPairing", "-pair", link, "-tab", "deck", "-noNotifications"]
        app.launch()
        let slow = app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Slow'")).firstMatch
        XCTAssertTrue(slow.waitForExistence(timeout: 20))
        slow.tap()
        let picker = app.buttons["Choose deck"]
        XCTAssertTrue(picker.waitForExistence(timeout: 10))
        picker.tap()
        app.buttons["Back to decks"].tap()
        XCTAssertTrue(slow.waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Other'")).firstMatch.exists)
    }

    func testMissingDeckOffersPairingWhenTheDeckListRejectsTheToken() throws {
        let app = try openMissingDeck(listStatus: 401)
        XCTAssertTrue(app.staticTexts["The deck code changed. Pair again with a fresh code."].waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["Pair again"].exists)
        XCTAssertFalse(app.buttons["Retry"].exists)
    }

    func testMissingDeckWithWorkingListStillShowsRemovedMessage() throws {
        let app = try openMissingDeck(listStatus: 200)
        XCTAssertTrue(app.staticTexts["This deck is off or was removed."].waitForExistence(timeout: 10))
        XCTAssertFalse(app.buttons["Pair again"].exists)
        XCTAssertTrue(app.buttons["Retry"].exists)
    }

    private func openMissingDeck(listStatus: Int) throws -> XCUIApplication {
        let server = try FakeProfilesCuebot()
        addTeardownBlock { server.stop() }
        server.setDecks(#"[{"id":"missing","name":"Missing","enabled":true},{"id":"other","name":"Other","enabled":true}]"#)
        server.setDeckListStatusAfterMissingStream(listStatus)
        let app = XCUIApplication()
        let link = "cuebot://pair?v=1&name=Fake&host=127.0.0.1&api=\(server.port)&http=\(server.port)&token=fake"
        app.launchArguments = ["-resetPairing", "-pair", link, "-tab", "deck", "-noNotifications"]
        app.launch()
        let missing = app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Missing'")).firstMatch
        XCTAssertTrue(missing.waitForExistence(timeout: 20))
        missing.tap()
        return app
    }
}
