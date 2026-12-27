import CuebotKit
import Foundation
import Observation

/// Actions pinned to the Dashboard, per paired Cuebot, and which of them ask before running.
@MainActor @Observable
final class QuickActionsStore {
    struct Pinned: Codable, Hashable, Identifiable {
        var id: String
        var name: String
        var askFirst: Bool
    }

    enum RunResult: Equatable { case started, failed(String) }

    private let defaults: UserDefaults
    private(set) var cuebotId: String?
    private(set) var pinned: [Pinned] = []
    private(set) var available: [ActionSummary] = []
    private(set) var loadError: String?
    private var client: CuebotClient?
    /// Ids of the actions Cuebot listed last since the event stream connected; nil until it has listed them.
    private var known: Set<String>?

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
    }

    private func key(_ id: String) -> String { "quickActions.\(id)" }

    func load(cuebotId: String?, client: CuebotClient?) {
        self.cuebotId = cuebotId
        self.client = client
        known = nil
        pinned = cuebotId.flatMap { defaults.data(forKey: key($0)) }.flatMap { try? JSONDecoder().decode([Pinned].self, from: $0) } ?? []
        available = []
    }

    /// The Cuebot's actions, for choosing which to pin.
    func fetchActions() async {
        do {
            try await loadActions()
        } catch {
            loadError = ConnectionStore.describe(error)
        }
    }

    /// For `actions.changed` (and with `fresh` when the event stream (re)connected): an error leaves the pins as they are.
    func sync(fresh: Bool) async {
        if fresh { known = nil }
        try? await loadActions()
    }

    /// Lists the actions and keeps the pinned ones current: renamed ones (an action keeps its id) get the new name, and
    /// one that was in the last list since the event stream connected but is gone now was deleted in Cuebot, so it is
    /// unpinned. A pinned action missing from the first list is kept, as it may belong to another profile.
    private func loadActions() async throws(CuebotError) {
        guard let client else { return }
        let actions = try await client.actions().sorted { ($0.group, $0.name) < ($1.group, $1.name) }
        guard client === self.client else { return }
        let ids = Set(actions.map(\.id))
        let previous = known
        known = ids
        available = actions
        loadError = nil
        let updated: [Pinned] = pinned.compactMap { pin in
            if let action = actions.first(where: { $0.id == pin.id }) {
                var renamed = pin
                renamed.name = action.name
                return renamed
            }
            return previous?.contains(pin.id) == true ? nil : pin
        }
        if updated != pinned {
            pinned = updated
            save()
        }
    }

    func isPinned(_ id: String) -> Bool { pinned.contains { $0.id == id } }

    func unpin(_ id: String) {
        pinned.removeAll { $0.id == id }
        save()
    }

    func toggle(_ action: ActionSummary) {
        if let index = pinned.firstIndex(where: { $0.id == action.id }) { pinned.remove(at: index) }
        else { pinned.append(Pinned(id: action.id, name: action.name, askFirst: false)) }
        save()
    }

    func setAskFirst(_ id: String, _ askFirst: Bool) {
        guard let index = pinned.firstIndex(where: { $0.id == id }) else { return }
        pinned[index].askFirst = askFirst
        save()
    }

    func move(from source: IndexSet, to destination: Int) {
        pinned.move(fromOffsets: source, toOffset: destination)
        save()
    }

    func run(_ action: Pinned) async -> RunResult {
        guard let client else { return .failed("Not connected") }
        do {
            try await client.runAction(action.id)
            return .started
        } catch {
            return .failed(error == .notFound ? "\(action.name) no longer exists in Cuebot." : ConnectionStore.describe(error))
        }
    }

    private func save() {
        guard let cuebotId else { return }
        defaults.set(try? JSONEncoder().encode(pinned), forKey: key(cuebotId))
    }
}
