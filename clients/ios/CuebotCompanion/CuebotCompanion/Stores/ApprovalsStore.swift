import CuebotKit
import Foundation
import Observation

/// The streamer's side: mods' changes that wait for an OK on the paired Cuebot (GET /api/v1/portal/changes), approved or
/// rejected from the phone (docs/design/MOD_PORTAL_PLAN.md, section 5). While the app is in front (so the menu's Mods
/// badge stays current from any page) the queue is loaded again on each `approvals.changed` event, and now and then in
/// case one was missed; a Cuebot from before that event is asked every few seconds. New ones show as notifications. Approving something the streamer changed since the mod asked needs a second tap,
/// as on the desktop.
@MainActor @Observable
final class ApprovalsStore {
    private(set) var pending: [PendingChange] = []
    /// False until the first answer.
    private(set) var loaded = false
    /// Cuebot answered 404: it is older than the approval queue on the REST API.
    private(set) var tooOld = false
    /// Changes that changed since the mod asked: the next approve uses the mod's version anyway.
    private(set) var conflicts: Set<String> = []
    private(set) var unavailable: String?
    private(set) var deciding = Set<String>()
    var message: String?

    /// Cuebot sends `approvals.changed` (its queue has a revision), so polling can be slow.
    private var live = false
    /// The event stream dropped: load the queue again once it is back.
    private var dropped = false
    /// Each new item alerts once (a notification), also while another page is on screen.
    private let alerts: RequestAlerts?

    init(alerts: RequestAlerts? = nil) {
        self.alerts = alerts
    }

    /// Keeps the queue current until the task is cancelled (the app goes to the background): on each `approvals.changed`, and
    /// every `fallbackInterval` in case one was missed, or every `interval` from a Cuebot without that event.
    func poll(_ connection: ConnectionStore, interval: Duration = .seconds(5), fallbackInterval: Duration = .seconds(60)) async {
        let watcher = Task { await watch(connection) }
        defer { watcher.cancel() }
        while !Task.isCancelled {
            await refresh(connection)
            try? await Task.sleep(for: live ? fallbackInterval : interval)
        }
    }

    private func watch(_ connection: ConnectionStore) async {
        guard let client = connection.client else { return }
        dropped = false
        let events = client.apiEvents(types: [CuebotClient.approvalsChanged]) { [weak self] state in
            Task { @MainActor [weak self] in
                guard let self else { return }
                if case .reconnecting = state { self.dropped = true }
                else if state == .connected && self.dropped {   // catch up on what was missed
                    self.dropped = false
                    await self.refresh(connection)
                }
            }
        }
        do {
            for try await _ in events { await refresh(connection) }
        } catch {
            // No event stream: the poll keeps asking every interval.
        }
    }

    func refresh(_ connection: ConnectionStore) async {
        guard let client = connection.client else {
            (pending, loaded) = ([], false)
            return
        }
        do {
            let queue = try await client.portalQueue()
            guard client === connection.client else { return }
            unavailable = nil
            pending = queue.changes
            live = queue.live
            alerts?.announce(pending, memory: "approvals", id: \.id) { change in
                change.isRequest ? RequestAlert(key: "request-\(change.id)", title: "Cuebot needs a yes", text: change.summary)
                    : RequestAlert(key: "change-\(change.id)", title: "A mod's change is waiting for you", text: change.summary)
            }
            conflicts = conflicts.filter { id in pending.contains { $0.id == id } }
            (loaded, tooOld) = (true, false)
        } catch .notFound {
            unavailable = "Update Cuebot on your computer to see requests."
            (pending, loaded, tooOld) = ([], true, true)
        } catch .http(status: 503, _) {
            unavailable = "The mod portal isn’t set up on this Cuebot."
            (pending, loaded) = ([], true)   // the mod portal is not set up on that Cuebot: nothing to approve
        } catch {
            if Task.isCancelled { return }
            unavailable = "Can’t check requests right now."
            connection.report(error)
        }
    }

    func decide(_ change: PendingChange, approve: Bool, _ connection: ConnectionStore) async {
        guard let client = connection.client else { return }
        guard deciding.insert(change.id).inserted else { return }
        defer { deciding.remove(change.id) }
        let stale = change.expires > 0 && change.expires <= Date.now.timeIntervalSince1970 * 1000
            ? "This request expired." : "This request was already decided."
        let force = approve && conflicts.contains(change.id)
        do {
            let d = try await client.decideChange(change.id, approve: approve, force: force)
            guard client === connection.client else { return }
            message = switch d.result {
            case .applied: "Approved: it is live now."
            case .rejected: "Rejected. Nothing changed."
            case .conflict: "'\(change.target)' changed since \(change.member) asked. Approve anyway replaces your version."
            case .notPending: stale
            case .failed: "Cuebot couldn’t carry out this request."
            }
            if d.result == .conflict { conflicts.insert(change.id) } else { conflicts.remove(change.id) }
            pending = d.pending
        } catch {
            connection.report(error)
            message = error == .notFound ? stale : ConnectionStore.describe(error)
            await refresh(connection)
        }
    }
}
