import XCTest
@testable import CuebotKit

final class CompanionLayoutTests: XCTestCase {
    func testResponsiveColumns() {
        XCTAssertEqual([719, 720, 1099, 1100].map { CompanionLayout.columns(width: CGFloat($0), groups: 3, accessible: false) }, [1, 2, 2, 3])
        XCTAssertEqual(CompanionLayout.columns(width: 1200, groups: 2, accessible: false), 2)
        XCTAssertEqual(CompanionLayout.columns(width: 1200, groups: 4, accessible: true), 1)
        XCTAssertEqual(CompanionLayout.actionColumns(width: 600, padding: 64), 3)
        XCTAssertEqual(CompanionLayout.actionColumns(width: 840, padding: 72), 4)
        XCTAssertEqual([280, 310, 650, 900].map { CompanionLayout.actionColumns(width: CGFloat($0)) }, [1, 2, 3, 4])
    }

    func testCompatibilityAndChips() throws {
        let items = try JSONDecoder().decode(
            [ConnectionInfo].self,
            from: Data(
                #"[{"name":"Unused","setUp":false},{"name":"Twitch","state":"Connected","setUp":true},{"name":"OBS","state":"Error","setUp":true},{"name":"Other","state":"Connected","setUp":true}]"#
                    .utf8))
        XCTAssertEqual(CompanionLayout.connections(items, all: false).map(\.name), ["OBS", "Twitch", "Other"])
        XCTAssertEqual(CompanionLayout.connections(items, all: true).count, 4)
        func chips(_ connections: [ConnectionInfo]) -> [String] {
            CompanionLayout.chips(
                reported: ["unused", "TWITCH"], observed: ["Twitch", "New"], senders: ["YouTube"], connections: connections, selection: "Old")
        }
        XCTAssertEqual(chips(items), ["Old", "TWITCH", "New", "YouTube"])
        XCTAssertEqual(chips([]), ["Old", "unused", "TWITCH", "New", "YouTube"])
        let old = ConnectionInfo(name: "Old", state: .unknown)
        XCTAssertEqual(CompanionLayout.connections([old], all: false), [old])
        XCTAssertEqual(chips([old]), chips([]))
        XCTAssertFalse(try JSONDecoder().decode(ChatSnapshot.self, from: Data("{}".utf8)).sendersKnown)
        XCTAssertTrue(try JSONDecoder().decode(ChatSnapshot.self, from: Data(#"{"sendablePlatforms":[]}"#.utf8)).sendersKnown)
    }

    func testDeckRecoveryAndBounds() {
        XCTAssertNil(CompanionLayout.deck(saved: "removed", available: ["a", "b"]))
        XCTAssertEqual(CompanionLayout.deck(saved: "removed", available: ["a"]), "a")
        XCTAssertEqual(CompanionLayout.deck(saved: "b", available: ["a", "b"]), "b")
        for size in [CGSize(width: 375, height: 550), CGSize(width: 880, height: 240)] {
            let grid = DeckLayout(size: size, rows: 2, columns: 4, gap: 8, padding: 12)
            XCTAssertLessThanOrEqual(grid.cell.height, grid.cell.width * 1.6)
            XCTAssertLessThanOrEqual(grid.cell.width, grid.cell.height * 1.6)
            XCTAssertEqual(grid.center(row: 1, column: 3).x - grid.center(row: 1, column: 1).x, 2 * (grid.cell.width + 8), accuracy: 0.001)
        }
    }

    func testContrast() {
        XCTAssertEqual(HexColor("#fff")!.contrast(with: HexColor("#000")!), 21, accuracy: 0.001)
        XCTAssertLessThan(HexColor("#aaa")!.contrast(with: HexColor("#ccc")!), 3)
    }

    func testFailedRequestIsNotAlreadyDecided() throws {
        let answer = try JSONDecoder().decode(ChangeDecision.self, from: Data(#"{"result":"failed","changes":[]}"#.utf8))
        XCTAssertEqual(answer.result, .failed)
    }

    func testModerationGroupsOnlyIdenticalUnavailableTools() throws {
        let response = #"""
        {"actions":[
          {"action":"delete","state":"onWebsite","websiteUrl":"https://example.com/chat","note":"Use chat"},
          {"action":"timeout","state":"onWebsite","websiteUrl":"https://example.com/chat","note":"Use chat"},
          {"action":"ban","state":"onWebsite","websiteUrl":"https://example.com/chat","note":"Use chat"},
          {"action":"unban","state":"onWebsite","websiteUrl":"https://example.com/users","note":"Use chat"},
          {"action":"warn","state":"works","note":"Use chat"}
        ]}
        """#
        let capabilities = try JSONDecoder().decode(PlatformCapabilities.self, from: Data(response.utf8))
        XCTAssertEqual(capabilities.sharedRestriction, [.delete, .timeout, .ban])
    }

    func testNumbers() {
        XCTAssertEqual(CompanionLayout.number("-1,5", multiplier: false), -1.5)
        for v in ["0", "-1", "inf", "NaN", ""] { XCTAssertNil(CompanionLayout.number(v, multiplier: true)) }
    }
}

extension CompanionLayoutTests {
    func testColumnsHaveNoHoles() {
        for t in 0...1 {
            for g in 0...1 {
                for l in 0...1 {
                    for width: CGFloat in [375, 800, 1200] {
                        let groups = t + g + l + 1
                        let count = CompanionLayout.columns(width: width, groups: groups, accessible: false)
                        let p = CompanionLayout.placement(timers: t, goals: g, leaders: l == 1, columns: count)
                        let used = [p.timers, p.goals, p.leaders, p.totals].compactMap { $0 }
                        XCTAssertEqual(used.count, groups)
                        XCTAssertEqual(Set(used), Set(0..<min(count, groups)))
                    }
                }
            }
        }
    }

    func testPatchUsesCompositedContrast() throws {
        let black = try XCTUnwrap(HexColor("#000"))
        let white = try XCTUnwrap(HexColor("#fff"))
        XCTAssertNil(white.titlePatch(on: black, picture: false))
        for (ink, base, picture) in [(white, white, false), (black, black, false),
                                      (white, white, true), (black, black, true),
                                      (HexColor("#ffffffaa")!, HexColor("#ffffff99")!.over(black), false)] {
            var patch = try XCTUnwrap(ink.titlePatch(on: base, picture: picture))
            let surface = patch.over(base)
            XCTAssertGreaterThanOrEqual(ink.over(surface).contrast(with: surface), 4.5)
            let floor = picture ? 0.55 : 0.35
            XCTAssertGreaterThanOrEqual(patch.alpha, floor)
            if patch.alpha > floor {
                patch.alpha -= 0.0001
                let lighter = patch.over(base)
                XCTAssertLessThan(ink.over(lighter).contrast(with: lighter), 4.5)
            }
        }
        XCTAssertFalse(CompanionLayout.validMinutes(1e18, remaining: 0))
        XCTAssertFalse(CompanionLayout.validMinutes(-1e18, remaining: 10))
        XCTAssertTrue(CompanionLayout.validMinutes(-1, remaining: 10))
    }
}
