import CuebotKit
import Foundation
import Observation

/// The deck shown on the Deck tab: the list of decks, the chosen one's live view, presses, pages and notifications.
@MainActor @Observable
final class DeckStore {
    enum PressResult: Equatable { case ok, failed }

    private static let deckKey = "deckId"
    private let defaults: UserDefaults

    private(set) var listed = false
    private(set) var decks: [DeckSummary] = []
    private(set) var decksError: String?
    private(set) var view: DeckView?
    private(set) var streamState: StreamState = .connecting
    private(set) var notification: DeckNotification?
    /// The last press result per item id, for the pressed / failed flash.
    private(set) var lastPress: [String: PressResult] = [:]

    private var key = DeckStore.deckKey
    private var streamGeneration = 0
    private(set) var removed = false
    private(set) var refused = false
    var pageError: String?
    private(set) var deckId: String? {
        didSet { defaults.set(deckId, forKey: key) }
    }

    private var client: CuebotClient?
    private var streamTask: Task<Void, Never>?
    /// Listens for "decks.changed", so a deck made, removed or renamed in Cuebot shows up here without reopening the app.
    private var listTask: Task<Void, Never>?
    private var listGeneration = 0
    /// The list's event stream dropped: load the list again once it is back.
    private var listDropped = false
    private var notificationTask: Task<Void, Never>?

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        deckId = defaults.string(forKey: Self.deckKey)
    }

    var isReconnecting: Bool {
        if case .reconnecting = streamState { return true }
        return false
    }

    /// Loads the deck list from the active Cuebot, opens the chosen deck (the only one, if there is just one) and keeps
    /// the list current while the app is open.
    func load(client: CuebotClient?, computer: String?) async {
        stop()
        listGeneration += 1
        view = nil
        pageError = nil
        listed = false
        decks = []
        decksError = nil
        notification = nil
        removed = false
        refused = false
        if let computer {
            key = "deckId." + computer
            // Only the originally active computer inherits the unscoped preference.
            if defaults.object(forKey: "deckId.legacyOwner") == nil {
                defaults.set(computer, forKey: "deckId.legacyOwner")
                if let old = defaults.string(forKey: Self.deckKey) { defaults.set(old, forKey: key) }
            }
            deckId = defaults.string(forKey: key)
        }
        self.client = client
        stopListWatch()
        guard client != nil else {
            stop()
            decks = []
            return
        }
        startListWatch()
        await reloadList()
    }

    /// Fetches the deck list again; a newer fetch wins over an older one that answers later.
    private func reloadList() async {
        guard let client else { return }
        listGeneration += 1
        let mine = listGeneration
        do {
            let fetched = try await client.decks().filter(\.enabled)
            guard mine == listGeneration else { return }
            listed = true
            decks = fetched
            decksError = nil
        } catch {
            if Task.isCancelled || mine != listGeneration { return }  // a newer load is on its way
            refused = error == .unauthorized
            decksError = ConnectionMessage.describe(error)
            return
        }
        if let id = CompanionLayout.deck(saved: deckId, available: decks.map(\.id)) {
            open(id)
        } else {
            removed = removed || deckId != nil
            stop()
            deckId = nil
            view = nil
        }
    }

    func showChooser() {
        stop()
        deckId = nil
        view = nil
        decksError = nil
        refused = false
    }

    func retry() async {
        stop()
        decksError = nil
        refused = false
        await reloadList()
    }

    func open(_ id: String) {
        guard let client, decks.contains(where: { $0.id == id }) else { return }
        if deckId == id, streamTask != nil { return }
        stop()
        removed = false
        refused = false
        decksError = nil
        pageError = nil
        notification = nil
        streamState = .connecting
        let generation = streamGeneration
        deckId = id
        if view?.id != id { view = nil }
        streamTask = Task { [weak self] in
            let events = client.deckEvents(id) { state in
                Task { @MainActor in
                    guard let self, self.streamGeneration == generation else { return }
                    self.streamState = state
                    if self.view == nil, case .reconnecting = state { self.decksError = "Connection interrupted. Reconnecting…" }
                }
            }
            do {
                for try await event in events {
                    guard let self, self.streamGeneration == generation else { return }
                    switch event.type {
                    case "state": if let view = try? event.decode(DeckView.self), view.id == id { self.decksError = nil; self.view = view }
                    case "notify": if let note = try? event.decode(DeckNotification.self) { self.show(note) }
                    default: break
                    }
                }
            } catch {
                guard let self, generation == self.streamGeneration, !Task.isCancelled else { return }
                self.streamTask = nil
                self.view = nil
                let reason = error as? CuebotError ?? .unreachable("Connection interrupted.")
                if reason == .notFound {
                    self.removed = true
                    self.deckId = nil
                    self.decks = self.decks.filter { $0.id != id }
                    self.decksError = "This deck is off or was removed."
                    // A Cuebot that was set up again has other decks and another token: then only pairing again helps.
                    do {
                        _ = try await client.decks()
                    } catch {
                        guard generation == self.streamGeneration, (error as? CuebotError) == .unauthorized else { return }
                        self.refused = true
                    }
                    return
                }
                self.refused = reason == .unauthorized
                self.decksError = ConnectionMessage.describe(reason)
            }
        }
    }

    private func startListWatch() {
        guard let client, listTask == nil else { return }
        let events = client.apiEvents(types: ["decks.changed"]) { [weak self] state in
            Task { @MainActor in await self?.listStreamChanged(state) }
        }
        listTask = Task { [weak self] in
            do {
                for try await _ in events {
                    guard let self else { return }
                    await self.reloadList()
                }
            } catch {
                // An older Cuebot without the event: the list still loads each time the app comes back.
            }
        }
    }

    private func listStreamChanged(_ state: StreamState) async {
        if case .reconnecting = state {
            listDropped = true
        } else if state == .connected && listDropped {  // catch up on what was missed
            listDropped = false
            await reloadList()
        }
    }

    private func stopListWatch() {
        listTask?.cancel()
        listTask = nil
    }

    /// Closes the live deck stream (before opening another deck, or when there is no deck to show).
    func stop() {
        streamGeneration += 1
        streamTask?.cancel()
        streamTask = nil
    }

    /// Closes the deck stream and stops watching the list (when the app goes to the background).
    func pause() {
        stop()
        stopListWatch()
    }

    /// After coming back to the foreground: reopens the deck, then loads the list again, since decks may have been
    /// added or removed meanwhile, and keeps watching it.
    func resume() {
        guard client != nil else { return }
        if streamTask == nil, let id = deckId { open(id) }
        startListWatch()
        Task { await reloadList() }
    }

    @discardableResult
    func press(_ item: DeckItem, on deck: String) async -> PressResult {
        guard let client, deck == deckId, view?.id == deck, view?.items.contains(item) == true, streamTask != nil, !isReconnecting else {
            return .failed
        }
        let result: PressResult
        do {
            try await client.press(deck: deck, item: item.id)
            result = .ok
        } catch {
            result = .failed
        }
        lastPress[item.id] = result
        return result
    }

    func page(_ delta: Int) async {
        guard let client, let deck = view?.id ?? deckId, let view, view.pageCount > 1 else { return }
        do { try await client.page(deck: deck, delta: delta); pageError = nil } catch { pageError = "Couldn’t change page. Try again." }
    }

    func dismissNotification() { notification = nil }

    private func show(_ note: DeckNotification) {
        notification = note
        notificationTask?.cancel()
        notificationTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(4))
            if !Task.isCancelled { self?.notification = nil }
        }
    }
}
