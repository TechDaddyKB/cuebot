import XCTest

/// Smoke tests: the app starts on iPhone and iPad, shows its tabs, and pairing by hand is possible.
final class LaunchTests: XCTestCase {
    override func setUp() { continueAfterFailure = false }

    /// CI simulators are slow: generous waits everywhere.
    private let wait: TimeInterval = 30

    /// A section in the side menu, opened with the hamburger first unless the menu is already open (or pinned).
    @MainActor
    private func tab(_ app: XCUIApplication, _ name: String) -> XCUIElement {
        SideMenuHelper.section(app, name, wait: wait)
    }

    /// A segment's selected state follows a tap a moment later on slow simulators: wait for it rather than checking once.
    @MainActor
    private func waitUntil(_ element: XCUIElement, isSelected selected: Bool, file: StaticString = #filePath, line: UInt = #line) {
        let done = XCTNSPredicateExpectation(predicate: NSPredicate(format: "isSelected == %@", NSNumber(value: selected)), object: element)
        XCTAssertEqual(XCTWaiter.wait(for: [done], timeout: wait), .completed,
                       "\(element) isSelected never became \(selected)", file: file, line: line)
    }

    @MainActor
    private func launchUnpaired(tab: String? = nil) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchArguments = ["-resetPairing", "-menu.pinned", "NO", "-noNotifications"] + (tab.map { ["-tab", $0] } ?? [])
        app.launch()
        return app
    }

    @MainActor
    func testOwnerAndModStartSeparatelyAndCanCancel() {
        let app = launchUnpaired()
        XCTAssertTrue(app.buttons["gate-join"].waitForExistence(timeout: wait))
        app.buttons["gate-join"].tap()
        XCTAssertTrue(app.navigationBars["Join with an invite"].waitForExistence(timeout: wait))
        XCTAssertFalse(app.textFields["pair-host"].exists)
        app.buttons["Cancel"].tap()
        app.buttons["gate-pair"].tap()
        XCTAssertTrue(app.buttons["pair-paste"].waitForExistence(timeout: wait))
        XCTAssertTrue(app.buttons["pair-photo"].exists)
        app.buttons["Cancel"].tap()
        XCTAssertTrue(app.buttons["gate-join"].waitForExistence(timeout: wait))
    }

    @MainActor
    func testStartsUnpairedWithTheFourTabs() {
        let app = launchUnpaired()
        XCTAssertTrue(app.staticTexts["Use your phone as a remote"].waitForExistence(timeout: wait))
        XCTAssertTrue(tab(app, "Deck").exists)
        XCTAssertTrue(tab(app, "Dashboard").exists)
        // Mods works without a paired Cuebot: a mod joins other streamers' portals by invite.
        tab(app, "Mods").tap()
        XCTAssertTrue(app.buttons["join-invite"].waitForExistence(timeout: wait))
        // Choosing a section closes the menu, so the page gets the whole screen.
        XCTAssertTrue(SideMenuHelper.waitUntilGone(app.buttons.matching(identifier: "Dashboard").firstMatch, timeout: wait))
        tab(app, "Settings").tap()
        XCTAssertTrue(app.buttons["pair-button"].waitForExistence(timeout: wait))
    }

    @MainActor
    func testFeedbackNeedsTextAndShowsWhatIsIncluded() async throws {
        let app = launchUnpaired(tab: "settings")
        XCTAssertTrue(app.buttons["pair-button"].waitForExistence(timeout: wait))
        let row = app.buttons["settings-feedback"]
        let list = app.collectionViews.firstMatch
        for _ in 0..<8 where !row.exists || !row.isHittable {
            if list.exists { list.swipeUp() } else { app.swipeUp() }
        }
        // A slow simulator can swallow the tap while the list still moves.
        let form = app.navigationBars["Send feedback"]
        for _ in 0..<3 where !form.exists {
            row.tap()
            _ = form.waitForExistence(timeout: 10)
        }
        XCTAssertTrue(form.exists, "The feedback form did not open")
        let send = app.buttons["feedback-send"]
        for _ in 0..<6 where !send.isHittable { app.swipeUp() }
        XCTAssertTrue(send.waitForExistence(timeout: wait))
        XCTAssertFalse(send.isEnabled)
        XCTAssertEqual(send.label, "Send publicly")
        let summary = app.descendants(matching: .any)["feedback-title"].firstMatch
        try await focusFeedbackField(summary, in: app)
        summary.typeText("Deck is blank")
        XCTAssertEqual(summary.value as? String, "Deck is blank")
        let details = app.descendants(matching: .any)["feedback-details"].firstMatch
        try await focusFeedbackField(details, in: app)
        details.typeText("It went blank")
        XCTAssertEqual(details.value as? String, "It went blank")
        for _ in 0..<6 where !send.isHittable { app.swipeUp() }
        XCTAssertTrue(send.isEnabled)
        app.buttons["Cancel"].tap()
        XCTAssertTrue(app.buttons["settings-feedback"].waitForExistence(timeout: wait))
    }

    @MainActor
    private func focusFeedbackField(_ field: XCUIElement, in app: XCUIApplication) async throws {
        let bar = app.navigationBars["Send feedback"]
        let keyboard = app.keyboards.firstMatch
        func visible(_ frame: CGRect) -> Bool {
            let bottom = keyboard.exists ? keyboard.frame.minY : app.frame.maxY
            return field.isHittable && !frame.isEmpty
                && frame.minY >= bar.frame.maxY && frame.maxY <= bottom
        }

        // XCTest can report a field as hittable while it is still moving behind the sheet's toolbar.
        var stable = false
        for _ in 0..<8 {
            guard field.exists else {
                app.swipeDown()
                continue
            }
            let frame = field.frame
            if !visible(frame) {
                app.swipeDown()
                continue
            }
            try await Task.sleep(for: .milliseconds(300))
            if field.exists && field.frame == frame && visible(frame) {
                stable = true
                break
            }
        }
        XCTAssertTrue(stable, "Feedback field never settled in the visible part of the form")
        field.tapUntilItHasTheKeyboard()
    }

    @MainActor
    func testPairingByHandAddsTheCuebot() {
        // Seed a persisted choice rather than locking the switch through the launch argument domain.
        let app = XCUIApplication()
        app.launchArguments = ["-resetPairing", "-saveMenuOff", "-noNotifications", "-tab", "settings"]
        app.launch()
        pairByHand(app)
        XCTAssertTrue(app.buttons["menu-button"].waitForExistence(timeout: wait))
    }

    @MainActor
    func testFirstPairUsesTabletDefault() {
        let app = XCUIApplication()
        app.launchArguments = ["-resetPairing", "-resetMenuChoice", "-noNotifications", "-tab", "settings"]
        app.launch()
        pairByHand(app)
        if UIDevice.current.userInterfaceIdiom == .pad {
            XCTAssertTrue(app.buttons["Deck"].waitForExistence(timeout: wait))
            XCTAssertFalse(app.buttons["menu-button"].exists)
        } else {
            XCTAssertTrue(app.buttons["menu-button"].waitForExistence(timeout: wait))
        }
    }

    @MainActor
    private func pairByHand(_ app: XCUIApplication) {
        XCTAssertTrue(app.buttons["pair-button"].waitForExistence(timeout: wait))
        app.buttons["pair-button"].tap()
        if app.buttons["Enter the details instead"].waitForExistence(timeout: 3) { app.buttons["Enter the details instead"].tap() }
        let host = app.textFields["pair-host"]
        XCTAssertTrue(host.waitForExistence(timeout: wait))
        host.tapUntilItHasTheKeyboard()
        host.typeText("127.0.0.1")
        let token = app.secureTextFields["pair-token"]
        if !token.isHittable { host.swipeUp() }
        token.tapUntilItHasTheKeyboard()
        token.typeText("test-token")
        app.buttons["pair-confirm"].tap()
        let row = app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS %@", "127.0.0.1:7475")).firstMatch
        XCTAssertTrue(row.waitForExistence(timeout: wait))
    }

    @MainActor
    func testAppearanceSwitchesToDarkAndBack() {
        let app = launchUnpaired(tab: "settings")
        let dark = app.buttons["Dark"]
        XCTAssertTrue(dark.waitForExistence(timeout: wait))
        dark.tap()
        waitUntil(dark, isSelected: true)
        // The choice is kept: it survives a relaunch.
        app.terminate()
        app.launchArguments = ["-tab", "settings"]
        app.launch()
        XCTAssertTrue(app.buttons["Dark"].waitForExistence(timeout: wait))
        waitUntil(app.buttons["Dark"], isSelected: true)
        app.buttons["System"].tap()
        waitUntil(app.buttons["System"], isSelected: true)
        waitUntil(app.buttons["Dark"], isSelected: false)
    }
}

/// The side menu that replaced the tab bar: sections are buttons named after them ("Deck", "Dashboard"...).
enum SideMenuHelper {
    @MainActor
    static func section(_ app: XCUIApplication, _ name: String, wait: TimeInterval) -> XCUIElement {
        let item = app.buttons.matching(identifier: name).firstMatch
        if !item.exists {
            let menu = app.buttons["menu-button"].firstMatch
            if menu.waitForExistence(timeout: wait) { menu.tap() }
            _ = item.waitForExistence(timeout: wait)
        }
        return item
    }

    @MainActor
    static func waitUntilGone(_ element: XCUIElement, timeout: TimeInterval) -> Bool {
        let gone = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == false"), object: element)
        return XCTWaiter.wait(for: [gone], timeout: timeout) == .completed
    }
}

extension XCUIElement {
    /// Taps a field until it can be typed in. A slow simulator can swallow the first tap, for example while a menu closes,
    /// and an open keyboard is not enough: it can still belong to another field.
    @MainActor
    func tapUntilItHasTheKeyboard(file: StaticString = #filePath, line: UInt = #line) {
        func hasKeyboard() -> Bool { value(forKey: "hasKeyboardFocus") as? Bool ?? false }
        for _ in 0..<3 where !hasKeyboard() {
            tap()
            let deadline = Date().addingTimeInterval(5)
            while !hasKeyboard() && Date() < deadline { RunLoop.current.run(until: Date().addingTimeInterval(0.2)) }
        }
        XCTAssertTrue(hasKeyboard(), "The field did not get the keyboard", file: file, line: line)
    }
}
