import XCTest

/// The Chat page's events card, fed by the Dashboard's activity feed, against the fake Cuebot of ProfileSwitchTests.
final class EventsCardTests: XCTestCase {
    override func setUp() { continueAfterFailure = false }

    private let wait: TimeInterval = 30

    @MainActor
    func testReadingFilterKeepsSendDestinationAndDraft() throws {
        let server = try FakeProfilesCuebot(chat: #"{"platforms":["Twitch","Kick"],"sendablePlatforms":["Twitch","Kick"],"botPlatforms":["Kick"]}"#)
        defer { server.stop() }
        let app = XCUIApplication()
        let link = "cuebot://pair?v=1&name=Fake&host=127.0.0.1&api=\(server.port)&http=\(server.port)&token=test-token"
        app.launchArguments = ["-noNotifications", "-resetPairing", "-pair", link, "-tab", "chat", "-eventsCard.visible", "NO"]
        app.launch()
        let twitch = app.buttons["Twitch"]
        XCTAssertTrue(twitch.waitForExistence(timeout: wait))
        twitch.tap()
        XCTAssertTrue(app.staticTexts["No messages from Twitch yet."].waitForExistence(timeout: wait))
        XCTAssertTrue(app.staticTexts["Sending to all platforms"].exists)
        XCTAssertTrue(app.buttons["chat-send-to"].label.contains("All platforms"))
        app.buttons["chat-send-to"].tap()
        app.buttons["chat-destination-Kick"].tap()
        XCTAssertTrue(app.buttons["chat-send-to"].label.contains("Kick"))
        let identity = app.buttons["chat-send-as"]
        XCTAssertTrue(identity.label.contains("Send as"))
        identity.tap()
        XCTAssertTrue(app.buttons["Broadcaster"].isHittable)
        XCTAssertTrue(app.buttons["Bot"].isHittable)
        app.buttons["Bot"].tap()
        XCTAssertTrue(identity.label.contains("Bot"))
        let input = app.textFields["chat-input"]
        input.tapUntilItHasTheKeyboard()
        input.typeText("Unsent test")
        app.buttons["All"].tap()
        XCTAssertEqual(input.value as? String, "Unsent test")
        XCTAssertTrue(app.buttons["chat-send-to"].label.contains("Kick"))
        XCTAssertFalse(app.staticTexts["Sending to all platforms"].exists)
    }

    @MainActor
    func testChatShowsTheNewestEventsAndSettingsCanHideTheCard() throws {
        let server = try FakeProfilesCuebot(feed: #"[{"platform":"Twitch","kind":"Cheer","user":"ann","title":"ann cheered 500 bits","amount":"500 bits"}]"#, chat: "{}")
        defer { server.stop() }
        let app = XCUIApplication()
        let link = "cuebot://pair?v=1&name=Fake&host=127.0.0.1&api=\(server.port)&http=\(server.port)&token=test-token"
        // Settings come from the command line too (the argument domain), so earlier runs cannot hide the card.
        app.launchArguments = ["-resetPairing", "-pair", link, "-tab", "chat", "-resetEventsChoice", "-menu.pinned", "NO"]
        app.launch()

        // In a short landscape window the list opens beside chat on demand.
        if app.frame.height < 480 && app.frame.width >= 520 {
            let toggle = app.buttons["events-toggle"]
            XCTAssertTrue(toggle.waitForExistence(timeout: wait))
            if toggle.value as? String == "Collapsed" { toggle.tap() }
            XCTAssertTrue(app.textFields["chat-input"].isHittable)
        }
        let event = app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS %@", "ann cheered 500 bits")).firstMatch
        XCTAssertTrue(event.waitForExistence(timeout: wait))
        XCTAssertTrue(app.descendants(matching: .any)["events-card"].exists)

        // The menu opens with the hamburger and closes once a section is chosen.
        SideMenuHelper.section(app, "Settings", wait: wait).tap()
        XCTAssertTrue(SideMenuHelper.waitUntilGone(app.buttons.matching(identifier: "Chat").firstMatch, timeout: wait))
        // Menu now comes before Chat events. Stop at each section in reading order.
        let list = app.collectionViews.firstMatch
        func reveal(_ row: XCUIElement) {
            for _ in 0..<15 where !row.isHittable {
                let start = list.coordinate(withNormalizedOffset: CGVector(dx: 0.55, dy: 0.76))
                let end = list.coordinate(withNormalizedOffset: CGVector(dx: 0.55, dy: 0.46))
                start.press(forDuration: 0.05, thenDragTo: end, withVelocity: .slow, thenHoldForDuration: 0.3)
            }
            XCTAssertTrue(row.waitForExistence(timeout: wait))
            XCTAssertTrue(row.isHittable)
        }
        reveal(app.switches["menu-pinned"])
        let visible = app.switches["events-visible"]
        for expected in [false, true] {
            reveal(visible)
            visible.coordinate(withNormalizedOffset: CGVector(dx: 0.92, dy: 0.5)).tap()
            XCTAssertEqual(visible.value as? String, expected ? "1" : "0")
            SideMenuHelper.section(app, "Chat", wait: wait).tap()
            XCTAssertTrue(app.textFields["chat-input"].waitForExistence(timeout: wait))
            XCTAssertEqual(app.descendants(matching: .any)["events-card"].exists, expected)
            if !expected {
                SideMenuHelper.section(app, "Settings", wait: wait).tap()
                XCTAssertTrue(app.buttons["pair-button"].waitForExistence(timeout: wait))
            }
        }
    }
}
