// Without this, Swift 6.3 crashes in the App Store build when it optimizes DeckLayout into the app.
import CoreGraphics
import Foundation

public enum CompanionLayout {
    public static func columns(width: CGFloat, groups: Int, accessible: Bool) -> Int {
        accessible || width < 720 ? 1 : width >= 1100 && groups >= 3 ? 3 : 2
    }

    public static func placement(timers: Int, goals: Int, leaders: Bool, columns: Int)
        -> (timers: Int?, goals: Int?, leaders: Int?, totals: Int)
    {
        let last = min(columns - 1, [timers > 0, goals > 0, leaders].filter { $0 }.count)
        let goal = columns == 3 && timers > 0 ? 1 : 0
        let live = timers > 0 || goals > 0
        let leader = live ? min(last, goals > 0 ? goal + 1 : 1) : 0
        let totals = last == 2 && timers > 0 && goals > 0 && leaders ? (timers <= goals ? 0 : 1) : last
        return (timers > 0 ? 0 : nil, goals > 0 ? goal : nil, leaders ? leader : nil, totals)
    }

    public static func validMinutes(_ minutes: Double, remaining: Double) -> Bool {
        abs(minutes * 60) < Double(Int.max) && remaining + minutes * 60 < Double(Int.max)
    }

    public static func actionColumns(width: CGFloat, padding: CGFloat = 0) -> Int {
        min(width < 600 ? 2 : width < 840 ? 3 : 4, max(1, Int((width - padding + 8) / 152)))
    }

    public static func inset(_ width: CGFloat) -> CGFloat { width < 600 ? 12 : width < 840 ? 16 : 20 }

    public static func deck(saved: String?, available: [String]) -> String? {
        if let saved, available.contains(saved) { return saved }
        return available.count == 1 ? available.first : nil
    }

    public static func connections(_ items: [ConnectionInfo], all: Bool) -> [ConnectionInfo] {
        let order: [ConnectionState] = [.error, .connecting, .connected, .unknown, .disconnected]
        return order.flatMap { state in items.filter { $0.state == state && (all || $0.setUp != false) } }
    }

    public static func chips(reported: [String], observed: [String], senders: [String], connections: [ConnectionInfo], selection: String?)
        -> [String]
    {
        let legacy = connections.isEmpty || connections.contains { $0.setUp == nil }
        let configured = Set(connections.filter { $0.setUp == true }.map { $0.name.lowercased() })
        var seen = Set<String>()
        let visible = reported.filter { legacy || configured.contains($0.lowercased()) }
        return ([selection].compactMap { $0 } + visible + observed + senders).filter {
            !$0.isEmpty && $0.lowercased() != "all" && seen.insert($0.lowercased()).inserted
        }
    }

    public static func number(_ text: String, multiplier: Bool) -> Double? {
        guard let n = Double(text.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: ",", with: ".")),
            n.isFinite, (n * 60).isFinite, !multiplier || n > 0
        else { return nil }
        return n
    }
}

/// Where the cells go: pure geometry, so it can be checked at any screen size.
public struct DeckLayout {
    public let cell: CGSize
    let origin: CGPoint
    let gap: CGFloat

    public init(size: CGSize, rows: Int, columns: Int, gap: CGFloat, padding: CGFloat) {
        let rows = CGFloat(max(1, rows)), columns = CGFloat(max(1, columns))
        let width = max(0, (size.width - 2 * padding - gap * (columns - 1)) / columns)
        let height = max(0, (size.height - 2 * padding - gap * (rows - 1)) / rows)
        let side = min(width, height * 1.6)  // a little wider than tall at most
        let cellHeight = min(height, width * 1.6)
        cell = CGSize(width: side, height: cellHeight)
        self.gap = gap
        let usedWidth = side * columns + gap * (columns - 1)
        let usedHeight = cellHeight * rows + gap * (rows - 1)
        origin = CGPoint(x: (size.width - usedWidth) / 2, y: (size.height - usedHeight) / 2)
    }

    public func center(row: Int, column: Int) -> CGPoint {
        CGPoint(
            x: origin.x + CGFloat(column) * (cell.width + gap) + cell.width / 2,
            y: origin.y + CGFloat(row) * (cell.height + gap) + cell.height / 2)
    }
}
