import Foundation
import Testing
@testable import CuebotKit

struct AlertMemoryTests {
    @Test func eachIdAlertsOnceAndAnsweredOnesAreForgotten() {
        var memory = AlertMemory()
        #expect(memory.fresh(["a", "b"], id: { $0 }) == ["a", "b"])
        #expect(memory.fresh(["a", "b"], id: { $0 }).isEmpty)
        #expect(memory.fresh(["b"], id: { $0 }).isEmpty)
        // "a" was answered and is back with the same id: it alerts again.
        #expect(memory.fresh(["a", "b"], id: { $0 }) == ["a"])
        #expect(memory.fresh(["", "c"], id: { $0 }) == ["c"])
    }

    @Test func survivesBeingSavedAndLoaded() throws {
        var memory = AlertMemory()
        _ = memory.fresh(["a"], id: { $0 })
        var loaded = try JSONDecoder().decode(AlertMemory.self, from: JSONEncoder().encode(memory))
        #expect(loaded.fresh(["a", "b"], id: { $0 }) == ["b"])
    }

    @Test func oldIdsExpire() {
        var memory = AlertMemory()
        let start = Date(timeIntervalSince1970: 1_000_000)
        _ = memory.fresh(["a"], id: { $0 }, now: start)
        #expect(memory.fresh(["a"], id: { $0 }, now: start.addingTimeInterval(60)).isEmpty)
        #expect(memory.fresh(["a"], id: { $0 }, now: start.addingTimeInterval(AlertMemory.keepFor + 1)) == ["a"])
    }

    @Test func readsThePortalsRequestList() {
        let answer: PortalAnswer = [
            "ok": .bool(true),
            "requests": .array([
                .object(["id": .string("r1"), "title": .string("Switch the category?"), "detail": .string("Twitch: Helldivers 2")]),
                .object(["id": .number(7), "title": .string("Second")]),
                .object(["title": .string("No id")]),
                .string("junk"),
            ]),
        ]
        #expect(PortalRequest.list(answer) == [PortalRequest(id: "r1", title: "Switch the category?", detail: "Twitch: Helldivers 2"),
                                               PortalRequest(id: "7", title: "Second")])
        #expect(PortalRequest.list(["ok": .bool(false), "error": .string("No")]).isEmpty)
    }

    @Test func aRequestIsTheRequestArea() {
        #expect(PendingChange(id: "1", member: "Cuebot", area: "request", target: "x").isRequest)
        #expect(!PendingChange(id: "2", member: "Ann", area: "commands", target: "x").isRequest)
    }
}
