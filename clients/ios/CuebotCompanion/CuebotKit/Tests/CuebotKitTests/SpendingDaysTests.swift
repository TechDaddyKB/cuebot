import Foundation
import Testing
@testable import CuebotKit

struct SpendingDaysTests {
    private static let json = #"{"currency":"USD","from":"2026-12-05","to":null,"platforms":{"all":{"total":12,"formattedTotal":"$12","spenders":[{"name":"Fox","rank":1,"formatted":"$12"}]},"twitch":{}}}"#
    private let range = SpendingDays.lastWeek()

    @Test func capabilities() throws {
        for (json, expected) in [(#"{"topSpenders":{"canPickDays":true}}"#, true), (#"{"topSpenders":{"periods":{"stream":{}}}}"#, false)] {
            let dashboard = try JSONDecoder().decode(Dashboard.self, from: Data(json.utf8))
            #expect(dashboard.topSpenders.canPickDays == expected)
        }
    }

    @Test func requestsAndPlatforms() async throws {
        let host = "days.test"
        let session = StubProtocol.session(host: host) { request in
            .init(body: request.url!.query!.contains("&to=") ? Self.json.replacingOccurrences(of: "null", with: #""2026-12-12""#) : Self.json)
        }
        let client = CuebotClient(endpoint: CuebotEndpoint(host: host, token: "test"), session: session)
        let date = try Date("2026-12-05T12:00:00Z", strategy: .iso8601)
        let utc = TimeZone(secondsFromGMT: 0)!
        var days = SpendingDays(from: SpendingDay(date, timeZone: utc))
        let since = try await client.spenders(days)
        #expect(since.to == nil && since.platforms["twitch"] != nil)
        #expect(since.platforms["all"]?.spenders.first?.name == "Fox")
        days.setTo(SpendingDay(date.addingTimeInterval(7 * 86400), timeZone: utc))
        let report = try await client.spenders(days)
        #expect(report.to == "2026-12-12")
        #expect(StubProtocol.requests(host: host).map { $0.url!.path + "?" + $0.url!.query! } == [
            "/api/v1/spenders?from=2026-12-05&limit=10", "/api/v1/spenders?from=2026-12-05&to=2026-12-12&limit=10"])
    }

    @Test func localDaysAndOrdering() throws {
        let now = try Date("2026-12-05T11:30:00Z", strategy: .iso8601)
        for (offset, first, last) in [(14,"2026-11-30","2026-12-06"),(-12,"2026-11-28","2026-12-04")] {
            var cal = Calendar(identifier: .buddhist)
            cal.timeZone = TimeZone(secondsFromGMT: offset * 3600)!
            var days = SpendingDays.lastWeek(today: now, calendar: cal)
            #expect(days.from.iso == first && days.to?.iso == last)
            #expect(days.from.label(locale: Locale(identifier: "en_US@calendar=buddhist")).hasSuffix("2026"))
            let original = days.from
            days.setFrom(SpendingDay(now.addingTimeInterval(86400), timeZone: cal.timeZone))
            #expect(days.to == days.from)
            days.setTo(original)
            #expect(days.from == original && days.to == original)
        }
    }

    private actor Replies {
        var calls = 0
        func next() throws -> SpendingReport {
            calls += 1
            if calls == 1 || calls == 3 { throw CuebotError.notFound }
            return try JSONDecoder().decode(SpendingReport.self, from: Data(json.utf8))
        }
    }

    @MainActor @Test func retryAndDashboardRefresh() async throws {
        let replies = Replies()
        let store = SpendingDaysStore()
        store.beginSession(computer: "A") { _ in try await replies.next() }
        store.show(range)
        await store.task?.value
        #expect(store.failed && store.report == nil)
        store.refresh()
        await store.task?.value
        #expect(!store.failed && store.report != nil)
        var board = TopSpenders()
        board.canPickDays = true
        store.dashboardUpdated(board)
        #expect(store.report != nil)
        await store.task?.value
        #expect(store.failed && store.report != nil)
        store.dashboardUpdated(board)
        await store.task?.value
        #expect(!store.failed && store.report != nil)
        #expect(await replies.calls == 4)
        store.dashboardUpdated(TopSpenders())
        #expect(store.selection == nil && store.report == nil)
    }

    @MainActor @Test func separateChoicesSurviveReconnectButNotAnotherComputer() async {
        let store = SpendingDaysStore()
        let since = SpendingDays(from: range.from)
        store.beginSession(computer: "A", fetch: nil)
        store.show(since)
        store.show(range)
        store.show(nil)
        #expect(store.lastSince == since && store.lastRange == range)
        store.show(range)
        store.platform = "twitch"
        store.beginSession(computer: "A") { _ in
            try JSONDecoder().decode(SpendingReport.self, from: Data(Self.json.utf8))
        }
        var board = TopSpenders()
        board.canPickDays = true
        store.dashboardUpdated(board)
        await store.task?.value
        #expect(store.selection == range && store.report != nil && store.platform == "twitch")
        store.beginSession(computer: "B", fetch: nil)
        #expect(store.selection == nil && store.report == nil)
        #expect(store.lastSince == nil && store.lastRange == nil && store.platform == "all")
    }

    @MainActor @Test func supersededResponses() async throws {
        for switchComputer in [false, true] {
            let store = SpendingDaysStore()
            let (stream, continuation) = AsyncStream<CheckedContinuation<SpendingReport, Never>>.makeStream()
            store.beginSession(computer: "A") { _ in await withCheckedContinuation { continuation.yield($0) } }
            store.show(range)
            let old = store.task
            var iterator = stream.makeAsyncIterator()
            let late = await iterator.next()
            if switchComputer {
                store.beginSession(computer: "B", fetch: nil)
                #expect(store.selection == nil && store.lastRange == nil)
            } else {
                store.show(SpendingDays(from: range.from))
                #expect(store.lastRange == range && store.lastSince?.from == range.from)
            }
            late?.resume(returning: try JSONDecoder().decode(SpendingReport.self, from: Data(Self.json.utf8)))
            await old?.value
            #expect(store.report == nil && !store.failed)
            if !switchComputer {
                let current = await iterator.next()
                current?.resume(returning: try JSONDecoder().decode(SpendingReport.self, from: Data(Self.json.utf8)))
                await store.task?.value
                #expect(store.report != nil)
            }
            continuation.finish()
        }
    }
}
