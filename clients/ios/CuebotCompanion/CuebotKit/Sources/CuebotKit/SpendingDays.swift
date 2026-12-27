import Foundation
import Observation

/// A civil day, independent of the calendar used to display it and any later change of time zone.
public struct SpendingDay: Comparable, Sendable {
    private let parts: DateComponents
    public var iso: String {
        String(format: "%04d-%02d-%02d", locale: Locale(identifier: "en_US_POSIX"),
               parts.year!, parts.month!, parts.day!)
    }

    public func label(locale: Locale = .current) -> String {
        let formatter = DateFormatter()
        formatter.locale = locale
        formatter.calendar = Calendar(identifier: .gregorian)
        formatter.dateFormat = "d MMM yyyy"
        return formatter.string(from: date())
    }

    public init(_ date: Date, timeZone: TimeZone = .current) {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        parts = calendar.dateComponents([.year, .month, .day], from: date)
    }

    public static func < (lhs: Self, rhs: Self) -> Bool { lhs.iso < rhs.iso }

    public func date(in timeZone: TimeZone = .current) -> Date {
        var noon = parts
        noon.hour = 12
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        return calendar.date(from: noon)!
    }
}

public struct SpendingDays: Equatable, Sendable {
    public private(set) var from: SpendingDay
    public private(set) var to: SpendingDay?

    public init(from: SpendingDay, to: SpendingDay? = nil) {
        self.from = from
        self.to = to.map { max(from, $0) }
    }

    public static func lastWeek(today: Date = .now, calendar: Calendar = .current) -> Self {
        let first = calendar.date(byAdding: .day, value: -6, to: today)!
        return Self(from: SpendingDay(first, timeZone: calendar.timeZone), to: SpendingDay(today, timeZone: calendar.timeZone))
    }

    public mutating func setFrom(_ day: SpendingDay) {
        from = day
        if let to, day > to { self.to = day }
    }

    public mutating func setTo(_ day: SpendingDay?) {
        to = day
        if let day, day < from { from = day }
    }
}

public struct SpendingReport: Decodable, Sendable {
    public let currency: String
    public let from: String
    public let to: String?
    public let platforms: [String: SpenderBoard]
}

/// One selection per dashboard. Changes invalidate the previous request immediately, even if
/// its transport ignores cancellation. Repeated refreshes of the same days are coalesced.
@MainActor @Observable
public final class SpendingDaysStore {
    public typealias Fetch = @Sendable (SpendingDays) async throws -> SpendingReport
    public private(set) var selection: SpendingDays?
    public private(set) var report: SpendingReport?
    public private(set) var failed = false
    public var period = "stream"
    public var platform = "all"
    public private(set) var lastRange: SpendingDays?
    public private(set) var lastSince: SpendingDays?
    private var computer: String?
    private var fetch: Fetch?
    private var generation = 0
    private var pending = false
    private(set) var task: Task<Void, Never>?

    public init() {}

    public func beginSession(computer: String?, fetch: Fetch?) {
        if self.computer != computer {
            selection = nil
            lastRange = nil
            lastSince = nil
            period = "stream"
            platform = "all"
            self.computer = computer
        }
        invalidate()
        self.fetch = fetch
    }

    private func invalidate() {
        generation += 1
        task?.cancel()
        task = nil
        pending = false
        report = nil
        failed = false
    }

    public func dashboardUpdated(_ spenders: TopSpenders) {
        if spenders.canPickDays { refresh() } else { show(nil) }
    }

    public func show(_ days: SpendingDays?) {
        if let days {
            if days.to == nil { lastSince = days } else { lastRange = days }
        }
        if selection != days {
            invalidate()
            selection = days
        }
        refresh()
    }

    public func refresh() {
        guard let selection, let fetch else { return }
        if task != nil {
            pending = true
            return
        }
        if report == nil { failed = false }
        let mine = generation
        task = Task { [weak self] in
            let result = try? await fetch(selection)
            guard let self, generation == mine else { return }
            task = nil
            if let result { report = result }
            failed = result == nil
            if pending {
                pending = false
                refresh()
            }
        }
    }
}
