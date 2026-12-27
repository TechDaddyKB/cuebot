import XCTest

/// Pairing links ask first, the not-paired screen pairs, and the Mods badge is current from any page.
final class CompanionGapsTests: XCTestCase {
    override func setUp() { continueAfterFailure = false }

    private let wait: TimeInterval = 30

    /// A pairing link, as Cuebot's QR code holds it.
    private static func pairingLink(name: String, host: String, port: UInt16, token: String) -> String {
        "cuebot://pair?v=1&name=\(name)&host=\(host)&api=\(port)&http=\(port)&token=\(token)"
    }

    @MainActor
    private func row(_ app: XCUIApplication, _ text: String) -> XCUIElement {
        app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS %@", text)).firstMatch
    }

    /// A cuebot://pair link from anywhere must not pair (or replace a token) until the user says yes. The link goes in
    /// through `-openURL` (the same handler as onOpenURL): XCUIApplication.open is flaky on CI simulators.
    @MainActor
    func testAPairingLinkAsksFirst() {
        let link = Self.pairingLink(name: "Stranger", host: "10.9.8.7", port: 7475, token: "t")
        let app = XCUIApplication()
        app.launchArguments = ["-resetPairing", "-tab", "settings", "-noNotifications", "-openURL", link]
        app.launch()
        let ask = app.alerts["Pair with Stranger?"]
        XCTAssertTrue(ask.waitForExistence(timeout: wait))
        XCTAssertTrue(ask.staticTexts.matching(NSPredicate(format: "label CONTAINS %@", "10.9.8.7:7475")).firstMatch.exists)
        ask.buttons["Cancel"].tap()
        XCTAssertTrue(SideMenuHelper.waitUntilGone(ask, timeout: wait))
        XCTAssertTrue(app.buttons["pair-button"].waitForExistence(timeout: wait))
        XCTAssertFalse(row(app, "10.9.8.7:7475").exists, "Cancel must not pair")

        app.terminate()
        app.launchArguments = ["-tab", "settings", "-noNotifications", "-openURL", link]
        app.launch()
        let again = app.alerts["Pair with Stranger?"]
        XCTAssertTrue(again.waitForExistence(timeout: wait))
        again.buttons["Pair"].tap()
        XCTAssertTrue(row(app, "10.9.8.7:7475").waitForExistence(timeout: wait))
    }

    @MainActor
    func testTheNotPairedScreenOpensPairing() {
        let app = XCUIApplication()
        app.launchArguments = ["-resetPairing", "-tab", "deck", "-noNotifications"]
        app.launch()
        let pair = app.buttons["gate-pair"]
        XCTAssertTrue(pair.waitForExistence(timeout: wait))
        pair.tap()
        XCTAssertTrue(app.navigationBars["Pair a Cuebot"].waitForExistence(timeout: wait))
    }

    /// The approval queue is checked from every page, not only Mods, so the menu shows how many wait.
    @MainActor
    func testTheModsBadgeShowsOnTheDeck() throws {
        let change = #"{"id":"c1","member":"Ann","area":"commands","kind":"command","target":"!hug","summary":"Ann changed '!hug'","at":1,"expires":2}"#
        let server = try FakeProfilesCuebot(changes: "[\(change)]")
        defer { server.stop() }
        let app = XCUIApplication()
        let link = Self.pairingLink(name: "Fake", host: "127.0.0.1", port: server.port, token: "test-token")
        app.launchArguments = ["-resetPairing", "-pair", link, "-tab", "deck", "-noNotifications"]
        app.launch()
        let mods = SideMenuHelper.section(app, "Mods", wait: wait)
        XCTAssertTrue(mods.waitForExistence(timeout: wait))
        expectation(for: NSPredicate(format: "label CONTAINS %@", "1 waiting"), evaluatedWith: mods)
        waitForExpectations(timeout: wait)
    }
}
