import CuebotKit
import SwiftUI
import XCTest

@MainActor
final class DeckIconTests: XCTestCase {
    func testLoadsIconsWithoutSymbolFallbacks() async throws {
        // Real Iconify responses. Neither name has a stand-in to trigger an appearance.
        let fixtures = [
            "mdi:water": #"<svg xmlns="http://www.w3.org/2000/svg" width="1em" height="1em" viewBox="0 0 24 24"><path fill="currentColor" d="M12 20a6 6 0 0 1-6-6c0-4 6-10.75 6-10.75S18 10 18 14a6 6 0 0 1-6 6"/></svg>"#,
            "mdi:bullhorn": #"<svg xmlns="http://www.w3.org/2000/svg" width="1em" height="1em" viewBox="0 0 24 24"><path fill="currentColor" d="M12 8H4a2 2 0 0 0-2 2v4a2 2 0 0 0 2 2h1v4a1 1 0 0 0 1 1h2a1 1 0 0 0 1-1v-4h3l5 4V4zm9.5 4c0 1.71-.96 3.26-2.5 4V8c1.53.75 2.5 2.3 2.5 4"/></svg>"#,
        ]
        var loaded = Set<String>()
        let host = UIHostingController(rootView: VStack {
            ForEach(fixtures.keys.sorted(), id: \.self) { name in
                DeckIconView(name: name, color: .white, size: 32) { key in
                    let icon = fixtures[key].flatMap(SVGIcon.init(svg:))
                    if icon != nil { loaded.insert(key) }
                    return icon
                }
            }
        })
        let window = UIWindow(frame: CGRect(x: 0, y: 0, width: 200, height: 200))
        window.rootViewController = host
        window.isHidden = false
        defer { window.isHidden = true }
        for _ in 0..<100 where loaded.count < fixtures.count {
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTAssertEqual(loaded, Set(fixtures.keys))
    }
}
