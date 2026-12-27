import CuebotKit
import Foundation
import Observation

/// The Dashboard tab's data: one /api/v1/dashboard snapshot, fetched again whenever a `dashboard.changed` event says
/// the revision moved on, plus the subathon and goal controls. The same event stream carries `actions.changed` and
/// `profiles.changed` for the pinned actions and the profile switcher (see `onActionsChanged`, `onProfilesChanged`).
@MainActor @Observable
final class DashboardStore {
    private(set) var dashboard: Dashboard?
    let spendingDays = SpendingDaysStore()
    /// Cuebot answered 404: it is older than the dashboard endpoint (the Deck tab still works).
    private(set) var tooOld = false
    private(set) var error: String?
    private(set) var streamState: StreamState = .connecting
    /// The last control that failed, shown under the cards for a few seconds.
    private(set) var failedControl: String?
    private(set) var controlError: String?

    /// Called on `actions.changed`, and with `fresh` true each time the event stream (re)connects, when an action
    /// deleted meanwhile cannot be told from one of another profile.
    var onActionsChanged: (@MainActor (_ fresh: Bool) async -> Void)?
    /// Called on `profiles.changed` and after the event stream reconnects.
    var onProfilesChanged: (@MainActor () async -> Void)?

    private var client: CuebotClient?
    private var streamTask: Task<Void, Never>?
    private var fetching = false
    private var fetchAgain = false
    /// Bumped by every load, so a fetch begun for an earlier Cuebot (or an earlier load) cannot land its result.
    private var generation = 0

    var isReconnecting: Bool {
        if case .reconnecting = streamState { return true }
        return false
    }

    func load(client: CuebotClient?, computer: String? = nil) async {
        stop()
        generation += 1
        fetching = false
        controlError = nil
        failedControl = nil
        self.client = client
        dashboard = nil
        tooOld = false
        error = nil
        guard let client else {
            spendingDays.beginSession(computer: computer, fetch: nil)
            return
        }
        spendingDays.beginSession(computer: computer) { try await client.spenders($0) }
        let mine = generation
        await refresh()
        if generation == mine && !tooOld && streamTask == nil { startStream() }
    }

    /// Fetches the snapshot; calls that arrive while a fetch runs are folded into one more fetch afterwards.
    func refresh() async {
        guard let client else { return }
        if fetching {
            fetchAgain = true
            return
        }
        let mine = generation
        fetching = true
        defer { if generation == mine { fetching = false } }
        repeat {
            fetchAgain = false
            do {
                let snapshot = try await client.dashboard()
                guard generation == mine else { return }
                if snapshot.revision >= (dashboard?.revision ?? .min) || snapshot.instanceId != dashboard?.instanceId {
                    dashboard = snapshot
                    spendingDays.dashboardUpdated(snapshot.topSpenders)
                }
                error = nil
            } catch .notFound {
                if generation == mine { tooOld = true }
            } catch {
                guard generation == mine, !Task.isCancelled else { return }   // a cancelled load is not an error
                self.error = ConnectionMessage.describe(error)
            }
        } while fetchAgain && generation == mine
    }

    private func startStream() {
        guard let client else { return }
        let mine = generation
        streamTask = Task { [weak self] in
            let types = ["dashboard.changed", CuebotClient.actionsChanged, CuebotClient.profilesChanged]
            let events = client.apiEvents(types: types) { state in
                Task { @MainActor in
                    guard let self, self.generation == mine else { return }
                    let wasReconnecting = self.isReconnecting
                    self.streamState = state
                    guard state == .connected else { return }
                    if wasReconnecting {   // catch up on what was missed
                        await self.refresh()
                        await self.onProfilesChanged?()
                    }
                    await self.onActionsChanged?(true)
                }
            }
            do {
                for try await event in events {
                    guard let self, self.generation == mine else { return }
                    switch event.apiEvent.type {
                    case CuebotClient.actionsChanged:
                        await self.onActionsChanged?(false)
                    case CuebotClient.profilesChanged:
                        await self.onProfilesChanged?()
                    default:
                        let revision = event.apiEvent.args["revision"]?.double.map(Int.init) ?? Int.max
                        if revision > (self.dashboard?.revision ?? -1) { await self.refresh() }
                    }
                }
            } catch {
                guard let self, self.generation == mine, !Task.isCancelled else { return }
                self.error = ConnectionMessage.describe(error as? CuebotError ?? .unreachable("\(error)"))
            }
        }
    }

    func stop() {
        streamTask?.cancel()
        streamTask = nil
    }

    func resume() {
        guard streamTask == nil, client != nil, !tooOld else { return }
        let mine = generation
        Task {
            await refresh()
            guard generation == mine, streamTask == nil else { return }
            startStream()
        }
    }

    // MARK: Controls

    func subathon(_ timer: SubathonTimer, _ command: CuebotClient.SubathonCommand) async {
        await control(timer.id) { try await $0.subathon(timer.id, command) }
    }

    func addTime(_ timer: SubathonTimer, seconds: Double) async {
        await control(timer.id) { try await $0.subathonTime(timer.id, add: seconds) }
    }

    func setMultiplier(_ timer: SubathonTimer, _ value: Double) async {
        await control(timer.id) { try await $0.subathonMultiplier(timer.id, value) }
    }

    func addPoints(_ goal: PointsGoal, _ points: Double) async {
        await control(goal.id) { try await $0.goalPoints(goal.id, add: points) }
    }

    func setPoints(_ goal: PointsGoal, _ points: Double) async {
        await control(goal.id) { try await $0.goalPoints(goal.id, set: points) }
    }

    func setMultiplier(_ goal: PointsGoal, _ value: Double) async {
        await control(goal.id) { try await $0.goalMultiplier(goal.id, value) }
    }

    func reset(_ goal: PointsGoal) async {
        await control(goal.id) { try await $0.goalReset(goal.id) }
    }

    private func control(_ id: String, _ call: (CuebotClient) async throws -> SubathonState) async {
        guard let client else { return }
        let mine = generation
        do {
            let state = try await call(client)
            guard generation == mine else { return }
            failedControl = nil
            if !state.timers.isEmpty || !state.goals.isEmpty { dashboard?.subathon = state }
            controlError = nil
        } catch {
            guard generation == mine else { return }
            failedControl = id
            controlError = ConnectionMessage.describe(error as? CuebotError ?? .unreachable(error.localizedDescription))
        }
    }
}
