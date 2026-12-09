import Foundation

/// Something waiting for a yes: a mod's change, or Cuebot's own request (e.g. "Switch the category to Helldivers 2?").
/// The app shows it as a notification. Like the Android app's `Alert`.
public struct RequestAlert: Hashable, Sendable {
    /// Stable per request, so the same request replaces its notification instead of adding a second one.
    public var key: String
    public var title: String
    public var text: String

    public init(key: String, title: String, text: String) {
        (self.key, self.title, self.text) = (key, title, text)
    }
}

/// Remembers which ids were already announced, so each request alerts once, also after the app restarts (the app saves
/// it). Ids that are gone (answered elsewhere, or expired) are forgotten, so the memory stays as small as the list.
public struct AlertMemory: Codable, Hashable, Sendable {
    /// When each id was first seen.
    public private(set) var seen: [String: Date] = [:]

    /// Ids are forgotten after this long even if still listed (Cuebot drops unanswered changes after 7 days).
    public static let keepFor: TimeInterval = 8 * 24 * 60 * 60

    public init() {}

    /// The items not announced before, in order. Items without an id are skipped.
    public mutating func fresh<T>(_ items: [T], id: (T) -> String, now: Date = .now) -> [T] {
        let ids = Set(items.map(id))
        seen = seen.filter { ids.contains($0.key) && now.timeIntervalSince($0.value) < Self.keepFor }
        var new: [T] = []
        for item in items {
            let key = id(item)
            guard !key.isEmpty, seen[key] == nil else { continue }
            seen[key] = now
            new.append(item)
        }
        return new
    }
}
