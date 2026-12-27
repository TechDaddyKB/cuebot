import CuebotKit
import SwiftUI

/// Connections, subathon timers, goals, top spenders, stream totals, the activity feed and pinned quick actions,
/// live from /api/v1/dashboard. On iPad the cards sit side by side.
struct DashboardTab: View {
    @Environment(DashboardStore.self) private var store
    @Environment(ConnectionStore.self) private var connection
    @Environment(ProfileStore.self) private var profiles
    @State private var amount: NumberPrompt?
    @State private var resetting: PointsGoal?
    @State private var period = "stream"
    @State private var platform = "all"
    @State private var editingActions = false

    @Environment(\.dynamicTypeSize) private var type
    @Environment(\.horizontalSizeClass) private var size

    var body: some View {
        NavigationStack {
            ConnectionGate {
                content
            }
            .safeAreaInset(edge: .top, spacing: 0) {
                if let profile = profiles.switchingTo { ProfileSwitchingBar(profile: profile) }
            }
            .navigationTitle("Dashboard")
            .sideMenuButton()
            .toolbarBackground(Color.cuebotGround, for: .navigationBar)
            .toolbar {
                if connection.status != nil {
                    ToolbarItem(placement: .topBarTrailing) {
                        Button {
                            editingActions = true
                        } label: {
                            if size == .regular {
                                HStack {
                                    Image(systemName: "bolt.badge.clock").accessibilityHidden(true); Text("Quick actions")
                                }
                            } else {
                                Label("Quick actions", systemImage: "bolt.badge.clock")
                            }
                        }
                    }
                }
            }
        }
        .sheet(isPresented: $editingActions) { QuickActionsEditor() }
    }

    @ViewBuilder private var content: some View {
        if store.tooOld {
            ContentUnavailableView {
                Label("Update Cuebot", systemImage: "arrow.down.circle")
            } description: {
                Text("Update Cuebot on your computer to use Dashboard.")
            }
        } else if let dashboard = store.dashboard {
            GeometryReader { geo in
                let timers = dashboard.subathon.timers
                let goals = dashboard.subathon.goals
                let leaders = !dashboard.topSpenders.periodKeys.isEmpty
                let groups = [!timers.isEmpty, !goals.isEmpty, leaders, true].filter { $0 }.count
                let count = CompanionLayout.columns(width: geo.size.width, groups: groups, accessible: type.isAccessibilitySize)
                let placement = CompanionLayout.placement(timers: timers.count, goals: goals.count, leaders: leaders, columns: count)
                ScrollView {
                    VStack(spacing: 0) {
                        if store.isReconnecting { ReconnectingBar() }
                        VStack(alignment: .leading, spacing: 16) {
                            if profiles.isShown { ProfileRow() }
                            ConnectionsStrip(connections: dashboard.connections)
                            if let error = store.controlError {
                                Label(error, systemImage: "exclamationmark.triangle").font(.footnote).foregroundStyle(Color.cuebotBad)
                            }
                            QuickActionsCard(editing: $editingActions, width: geo.size.width)
                            HStack(alignment: .top, spacing: 16) {
                                ForEach(0..<min(count, groups), id: \.self) { column in
                                    VStack(spacing: 16) {
                                        if placement.timers == column {
                                            ForEach(timers) { SubathonCard(timer: $0, amount: $amount) }
                                        }
                                        if placement.goals == column {
                                            ForEach(goals) { GoalCard(goal: $0, amount: $amount, resetting: $resetting) }
                                        }
                                        if placement.leaders == column {
                                            TopSpendersCard(spenders: dashboard.topSpenders, period: $period, platform: $platform)
                                        }
                                        if placement.totals == column { TotalsCard(totals: dashboard.totals) }
                                    }.frame(maxWidth: .infinity)
                                }
                            }
                            FeedCard(feed: dashboard.feed)
                        }
                        .padding(CompanionLayout.inset(geo.size.width))
                    }
                }
            }
            .background(Color.cuebotGround)
            .sheet(item: $amount) { NumberEntry(prompt: $0) }
            .confirmationDialog("Reset \(resetting?.name ?? "")?", isPresented: Binding(
                get: { resetting != nil }, set: { if !$0 { resetting = nil } }
            ), titleVisibility: .visible, presenting: resetting) { goal in
                Button("Cancel", role: .cancel) {}
                Button("Reset to 0", role: .destructive) { Task { await store.reset(goal) } }
            } message: { _ in Text("This sets points to 0 and starts the steps over.") }
            .refreshable {
                async let board: Void = store.refresh()
                async let personas: Void = profiles.refresh()
                _ = await (board, personas)
            }
        } else if let error = store.error {
            ContentUnavailableView {
                Label("Dashboard unavailable", systemImage: "exclamationmark.triangle")
            } description: {
                Text(error)
            } actions: {
                Button("Retry") { Task { await store.refresh() } }
            }
        } else {
            ProgressView("Loading the dashboard…")
        }
    }
}

/// A card: a titled, rounded group.
struct Card<Content: View>: View {
    let title: String
    var systemImage: String?
    var edit: (() -> Void)? = nil
    @ViewBuilder var content: () -> Content

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label {
                    Text(title).font(.headline)
                } icon: {
                    if let systemImage { Image(systemName: systemImage).foregroundStyle(.tint) }
                }
                if let edit { Spacer(); Button("Edit", action: edit).frame(minWidth: 44, minHeight: 44) }
            }
            content()
        }
        .padding()
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.cuebotCard, in: RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Color.cuebotLine, lineWidth: 0.5))
    }
}

// MARK: Connections

struct ConnectionsStrip: View {
    let connections: [ConnectionInfo]
    @State private var all = false
    @State private var shown: ConnectionInfo?

    var body: some View {
        let hidden = connections.filter { $0.setUp == false }.count
        if hidden == connections.count && hidden > 0 {
            Text("No apps connected yet. Set them up in Cuebot on your computer.").font(.footnote)
        }
        ScrollView(.horizontal) {
            HStack(spacing: 8) {
                ForEach(CompanionLayout.connections(connections, all: all)) { item in
                    Button {
                        shown = item
                    } label: {
                        HStack(spacing: 6) {
                            Image(
                                systemName: item.state == .error
                                    ? "exclamationmark.triangle.fill"
                                    : item.state == .disconnected
                                        ? "minus.circle" : item.state == .connected ? "checkmark.circle.fill" : "circle.dotted"
                            )
                            .foregroundStyle(item.state.color)
                            Text(item.name).font(.footnote.weight(.medium))
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(Color.cuebotCard, in: Capsule())
                        .overlay(Capsule().strokeBorder(Color.cuebotLine, lineWidth: 0.5))
                        .frame(minHeight: 44).contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("\(item.name), \(item.state.rawValue)")
                }
                if hidden > 0 {
                    Button(all ? "Show fewer" : "Show all (\(hidden))") { all.toggle() }.frame(minHeight: 44)
                }
            }
        }
        .alert(shown?.name ?? "", isPresented: Binding(get: { shown != nil }, set: { if !$0 { shown = nil } })) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(shown.map { $0.status.isEmpty ? $0.state.rawValue : "\($0.state.rawValue): \($0.status)" } ?? "")
        }
    }
}

extension ConnectionState {
    var color: Color {
        switch self {
        case .connected: .cuebotGood
        case .connecting: .cuebotWarn
        case .error: .cuebotBad
        case .disconnected, .unknown: .cuebotMuted
        }
    }
}

/// Measure the native controls at their ideal sizes before breaking the row.
struct WrappingControls: Layout {
    private func arrange(_ width: CGFloat, _ views: Subviews, at origin: CGPoint? = nil) -> CGSize {
        var x: CGFloat = 0, y: CGFloat = 0, height: CGFloat = 0
        for view in views {
            let ideal = view.sizeThatFits(.unspecified)
            let proposal = ProposedViewSize(width: min(width, ideal.width), height: nil)
            let size = view.sizeThatFits(proposal)
            if x > 0 && x + size.width > width {
                x = 0
                y += height + 6
                height = 0
            }
            height = max(height, size.height, 44)
            if let origin {
                view.place(
                    at: CGPoint(x: origin.x + x, y: origin.y + y + max(44, size.height) / 2),
                    anchor: .leading, proposal: proposal)
            }
            x += max(44, size.width) + 8
        }
        return CGSize(width: width, height: y + height)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        arrange(proposal.replacingUnspecifiedDimensions().width, subviews)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        _ = arrange(bounds.width, subviews, at: bounds.origin)
    }
}

// MARK: Subathon

private struct DashboardControlStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.subheadline.weight(.medium))
            .padding(.horizontal, 9)
            .padding(.vertical, 6)
            .frame(minWidth: 44, minHeight: 44)
            .foregroundStyle(Color.accentColor)
            .background(Color.accentColor.opacity(configuration.isPressed ? 0.25 : 0.12), in: Capsule())
            .contentShape(Rectangle())
    }
}

struct SubathonCard: View {
    @Environment(DashboardStore.self) private var store
    let timer: SubathonTimer
    @Binding var amount: NumberPrompt?

    enum Ask: Identifiable { case minutes, multiplier; var id: Self { self } }

    var body: some View {
        Card(title: timer.name.isEmpty ? "Subathon" : timer.name, systemImage: "timer") {
            // Counted down here from endsAt: no update from Cuebot is needed every second.
            TimelineView(.periodic(from: .now, by: 1)) { context in
                Text(SubathonTimer.format(timer.remaining(at: context.date)))
                    .font(.system(size: 44, weight: .bold, design: .rounded).monospacedDigit())
                    .contentTransition(.numericText(countsDown: true))
                    .frame(maxWidth: .infinity, alignment: .center)
                    .accessibilityLabel("Time left")
            }
            WrappingControls {
                Text(timer.state.label).font(.caption.weight(.semibold))
                    .padding(.horizontal, 8).padding(.vertical, 3)
                    .background(timer.state.color.opacity(0.2), in: Capsule())
                    .foregroundStyle(timer.state.color)
                Text("Added \(SubathonTimer.format(timer.added))").font(.caption).foregroundStyle(Color.cuebotMuted)
                Text(Self.multiplierText(timer.multiplier)).font(.caption.weight(.bold)).foregroundStyle(Color.cuebotMuted)
            }
            WrappingControls {
                Group {
                    switch timer.state {
                    case .running:
                        Button {
                            Task { await store.subathon(timer, .pause) }
                        } label: {
                            Label("Pause", systemImage: "pause.fill")
                        }
                    case .paused:
                        Button {
                            Task { await store.subathon(timer, .resume) }
                        } label: {
                            Label("Resume", systemImage: "play.fill")
                        }
                    default:
                        Button {
                            Task { await store.subathon(timer, .start) }
                        } label: {
                            Label("Start", systemImage: "play.fill")
                        }
                    }
                }
                .fixedSize()
                Button("+1 min") { Task { await store.addTime(timer, seconds: 60) } }
                Button("+5 min") { Task { await store.addTime(timer, seconds: 300) } }
                Menu {
                    Button("Add or remove minutes…") { amount = prompt(.minutes) }
                    Divider()
                    ForEach([0.5, 1, 2], id: \.self) { value in
                        Button(Self.multiplierText(value)) { Task { await store.setMultiplier(timer, value) } }
                    }
                    Button("Other multiplier…") { amount = prompt(.multiplier) }
                } label: {
                    Image(systemName: "ellipsis").imageScale(.large)
                }
                .accessibilityLabel("More timer controls")
            }
            .buttonStyle(DashboardControlStyle())
            if store.failedControl == timer.id, let error = store.controlError {
                Label(error, systemImage: "exclamationmark.triangle").font(.callout)
            }
        }
    }

    private func prompt(_ ask: Ask) -> NumberPrompt {
        switch ask {
        case .minutes:
            NumberPrompt(id: "timer:\(timer.id)",
                title: "Add time", message: "Minutes to add (negative takes time off).", placeholder: "10",
                remaining: timer.remaining(at: .now)
            ) { value in
                Task { await store.addTime(timer, seconds: value * 60) }
            }
        case .multiplier:
            NumberPrompt(id: "timer:\(timer.id)", title: "Set multiplier", message: "How much each event adds, e.g. 1.5.", placeholder: "1.5") { value in
                if value > 0 { Task { await store.setMultiplier(timer, value) } }
            }
        }
    }

    static func multiplierText(_ value: Double) -> String { value.formatted(.number.precision(.fractionLength(0...2))) + "×" }
}

extension SubathonTimer.State {
    var label: String {
        switch self {
        case .running: "Running"
        case .paused: "Paused"
        case .stopped: "Stopped"
        case .ended: "Ended"
        case .unknown: "Unknown"
        }
    }

    var color: Color {
        switch self {
        case .running: .cuebotGood
        case .paused: .cuebotWarn
        default: .cuebotMuted
        }
    }
}

// MARK: Goals

struct GoalCard: View {
    @Environment(DashboardStore.self) private var store
    let goal: PointsGoal
    @Binding var amount: NumberPrompt?
    @Binding var resetting: PointsGoal?

    enum Ask: Identifiable { case add, set, multiplier; var id: Self { self } }

    var body: some View {
        Card(title: goal.name.isEmpty ? "Goal" : goal.name, systemImage: "flag.checkered") {
            HStack(alignment: .firstTextBaseline) {
                Text(goal.points.formatted()).font(.system(size: 34, weight: .bold, design: .rounded).monospacedDigit())
                Text("points").foregroundStyle(Color.cuebotMuted)
                Spacer()
                if goal.multiplier != 1 {
                    Text(SubathonCard.multiplierText(goal.multiplier)).font(.caption.weight(.bold)).foregroundStyle(Color.cuebotMuted)
                }
            }
            ProgressView(value: goal.progressToNext)
                .accessibilityLabel(goal.next.map { "Progress to \($0.name)" } ?? "All steps reached")
            if let next = goal.next {
                Text("Next: \(next.name) at \(next.points.formatted())").font(.subheadline)
            } else if !goal.steps.isEmpty {
                Text("Every step reached").font(.subheadline).foregroundStyle(Color.cuebotGood)
            }
            if !goal.steps.isEmpty {
                VStack(alignment: .leading, spacing: 4) {
                    ForEach(Array(goal.steps.enumerated()), id: \.offset) { _, step in
                        Label {
                            Text("\(step.name) · \(step.points.formatted())")
                        } icon: {
                            Image(systemName: step.reached || goal.points >= step.points ? "checkmark.circle.fill" : "circle")
                                .foregroundStyle(step.reached || goal.points >= step.points ? Color.cuebotGood : Color.cuebotMuted)
                        }
                        .font(.footnote)
                    }
                }
            }
            WrappingControls {
                Button("+1") { Task { await store.addPoints(goal, 1) } }
                Button("+5") { Task { await store.addPoints(goal, 5) } }
                Button("+10") { Task { await store.addPoints(goal, 10) } }
                Menu {
                    Button("Add points…") { amount = prompt(.add) }
                    Button("Set points…") { amount = prompt(.set) }
                    Button("Multiplier…") { amount = prompt(.multiplier) }
                    Divider()
                    Button("Reset", role: .destructive) { resetting = goal }
                } label: {
                    Image(systemName: "ellipsis").imageScale(.large)
                }
                .accessibilityLabel("More goal controls")
            }
            .buttonStyle(DashboardControlStyle())
            if store.failedControl == goal.id, let error = store.controlError {
                Label(error, systemImage: "exclamationmark.triangle").font(.callout)
            }
        }
    }

    private func prompt(_ ask: Ask) -> NumberPrompt {
        switch ask {
        case .add:
            NumberPrompt(id: "goal:\(goal.id)", title: "Add points", message: "Negative takes points off.", placeholder: "25") { value in
                Task { await store.addPoints(goal, value) }
            }
        case .set:
            NumberPrompt(id: "goal:\(goal.id)", title: "Set points", message: "The goal's new total.", placeholder: "100") { value in
                Task { await store.setPoints(goal, value) }
            }
        case .multiplier:
            NumberPrompt(id: "goal:\(goal.id)", title: "Set multiplier", message: "How much each event counts, e.g. 2.", placeholder: "2") { value in
                if value > 0 { Task { await store.setMultiplier(goal, value) } }
            }
        }
    }
}

// MARK: Top spenders

struct TopSpendersCard: View {
    let spenders: TopSpenders
    @Binding var period: String
    @Binding var platform: String

    var body: some View {
        let periods = spenders.periodKeys
        let current = periods.contains(period) ? period : periods.first ?? "stream"
        let platforms = spenders.platformKeys(period: current)
        let shownPlatform = platforms.contains(platform) ? platform : "all"
        let board = spenders.board(period: current, platform: shownPlatform)
        Card(title: "Top spenders", systemImage: "crown") {
            Picker("Period", selection: $period) {
                ForEach(periods, id: \.self) { Text(Self.periodName($0)).tag($0) }
            }
            .pickerStyle(.menu)
            if platforms.count > 1 {
                Picker("Platform", selection: $platform) {
                    ForEach(platforms, id: \.self) {
                        Text($0 == "all" ? "All platforms" : $0.lowercased() == "youtube" ? "YouTube" : $0.capitalized).tag($0)
                    }
                }
            }
            if board.spenders.isEmpty {
                Text("No spenders for this period.").foregroundStyle(Color.cuebotMuted)
            } else {
                ForEach(board.spenders.prefix(5)) { spender in
                    HStack {
                        Text("\(spender.rank)").font(.headline.monospacedDigit()).frame(width: 24)
                        PlatformIcon(platform: spender.platform)
                        Text(spender.name).lineLimit(1)
                        Spacer()
                        Text(spender.formatted).font(.body.monospacedDigit().weight(.semibold))
                    }
                    .accessibilityElement(children: .combine)
                }
            }
            if !board.formattedTotal.isEmpty {
                Text("Total \(board.formattedTotal)").font(.caption).foregroundStyle(Color.cuebotMuted)
            }
        }
    }

    static func periodName(_ key: String) -> String {
        switch key {
        case "stream": "Stream"
        case "day": "Day"
        case "week": "Week"
        case "month": "Month"
        case "year": "Year"
        case "alltime", "all": "All time"
        default: key.capitalized
        }
    }
}

// MARK: Totals

struct TotalsCard: View {
    @Environment(\.dynamicTypeSize) private var type
    let totals: [String: JSONValue]

    var body: some View {
        let rows = StreamTotals.rows(totals)
        if rows.isEmpty {
            Text("This stream · Nothing counted yet").foregroundStyle(Color.cuebotMuted)
        } else {
            Card(title: "This stream", systemImage: "chart.bar") {
                LazyVGrid(
                    columns: [GridItem(.adaptive(minimum: type.isAccessibilitySize ? 240 : 110), alignment: .leading)], alignment: .leading,
                    spacing: 12
                ) {
                    ForEach(rows) { row in
                        VStack(alignment: .leading, spacing: 2) {
                            Text(row.value).font(.title2.weight(.bold).monospacedDigit())
                            Text(row.label).font(.caption.weight(.medium))
                            if !row.detail.isEmpty { Text(row.detail).font(.caption2).foregroundStyle(Color.cuebotMuted) }
                        }
                        .accessibilityElement(children: .combine)
                    }
                }
            }
        }
    }
}

// MARK: Feed

struct FeedCard: View {
    @Environment(\.dynamicTypeSize) private var type
    let feed: [FeedItem]

    var body: some View {
        if feed.isEmpty {
            Text("Activity · No events yet").foregroundStyle(Color.cuebotMuted)
        } else {
            Card(title: "Activity", systemImage: "list.bullet.rectangle") {
                ForEach(Array(feed.prefix(50).enumerated()), id: \.offset) { _, item in
                    let layout =
                        type.isAccessibilitySize
                        ? AnyLayout(VStackLayout(alignment: .leading)) : AnyLayout(HStackLayout(alignment: .top, spacing: 10))
                    layout {
                        PlatformIcon(platform: item.platform)
                        VStack(alignment: .leading, spacing: 2) {
                            HStack(spacing: 6) {
                                Text(item.title.isEmpty ? "\(item.user) · \(item.kind)" : item.title).font(.subheadline.weight(.semibold))
                                if item.isTest {
                                    Text("TEST").font(.caption2.weight(.bold)).padding(.horizontal, 5).padding(.vertical, 1)
                                        .background(Color.cuebotWarn.opacity(0.22), in: Capsule()).foregroundStyle(Color.cuebotWarn)
                                }
                            }
                            if !item.detail.isEmpty { Text(item.detail).font(.footnote).foregroundStyle(Color.cuebotMuted).lineLimit(3) }
                        }
                        Spacer(minLength: 4)
                        VStack(alignment: .trailing, spacing: 2) {
                            if !item.amount.isEmpty { Text(item.amount).font(.footnote.weight(.semibold)) }
                            if let date = Self.date(item.time) { RelativeTime(date: date).font(.caption2).foregroundStyle(Color.cuebotMuted) }
                        }
                    }
                    .accessibilityElement(children: .combine)
                    Divider()
                }
            }
        }
    }

    static func date(_ text: String) -> Date? {
        let iso = ISO8601DateFormatter()
        iso.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let date = iso.date(from: text) { return date }
        iso.formatOptions = [.withInternetDateTime]
        return iso.date(from: text)
    }
}

struct PlatformIcon: View {
    let platform: String

    var body: some View {
        let symbol =
            switch platform.lowercased() {
            case "twitch": "tv.fill"
            case "youtube": "play.rectangle.fill"
            case "kick": "k.circle.fill"
            case "rumble": "r.circle.fill"
            case "": "circle.fill"
            default: "dollarsign.circle.fill"
            }
        let color =
            platform.isEmpty
            ? Color.cuebotMuted
            : ["twitch", "youtube", "kick", "rumble"].contains(platform.lowercased()) ? Color.platform(platform) : .accentColor
        Image(systemName: symbol).foregroundStyle(color).frame(width: 22).accessibilityLabel(platform)
    }
}

// MARK: Quick actions

struct QuickActionsCard: View {
    @Environment(QuickActionsStore.self) private var actions
    @Binding var editing: Bool
    let width: CGFloat
    @Environment(\.dynamicTypeSize) private var type
    @State private var confirming: QuickActionsStore.Pinned?
    @State private var result: (id: String, result: QuickActionsStore.RunResult)?
    @State private var tick = 0

    var body: some View {
        Group {
            if actions.pinned.isEmpty {
                Button {
                    editing = true
                } label: {
                    Label("Pin quick actions", systemImage: "pin").frame(minHeight: 44)
                }
            } else {
                Card(title: "Quick actions", systemImage: "bolt.fill", edit: { editing = true }) {
                    let count =
                        type.isAccessibilitySize ? 1 : CompanionLayout.actionColumns(width: width, padding: CompanionLayout.inset(width) * 2 + 32)
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: count), spacing: 8) {
                        ForEach(actions.pinned) { pinned in
                            Button {
                                if pinned.askFirst { confirming = pinned } else { run(pinned) }
                            } label: {
                                HStack {
                                    if pinned.askFirst { Image(systemName: "checkmark.shield").accessibilityLabel("Asks first") }
                                    Text(pinned.name)
                                }
                                .font(.subheadline.weight(.semibold))
                                .fixedSize(horizontal: false, vertical: true)
                                .frame(maxWidth: .infinity, minHeight: 44)
                            }
                            .buttonStyle(.borderedProminent)
                            .tint(tint(for: pinned))
                        }
                    }
                }
            }
            if case .started? = result?.result, let name = actions.pinned.first(where: { $0.id == result?.id })?.name {
                Text("Started \(name)").font(.footnote)
            }
            if case .failed(let message)? = result?.result { Text(message).font(.footnote).foregroundStyle(Color.cuebotBad) }
        }
        .sensoryFeedback(trigger: tick) { _, _ in
            if case .failed? = result?.result { return .error }
            return .success
        }
        .confirmationDialog(
            "Run \(confirming?.name ?? "")?", isPresented: Binding(get: { confirming != nil }, set: { if !$0 { confirming = nil } }),
            titleVisibility: .visible, presenting: confirming
        ) { action in
            Button("Cancel", role: .cancel) {}
            Button("Run") { run(action) }
        }
    }

    private func tint(for pinned: QuickActionsStore.Pinned) -> Color {
        guard result?.id == pinned.id else { return .accentColor }
        if case .failed = result?.result { return .cuebotBad }
        return .cuebotGood
    }

    private func run(_ pinned: QuickActionsStore.Pinned) {
        Task {
            let outcome = await actions.run(pinned)
            result = (pinned.id, outcome)
            tick += 1
            try? await Task.sleep(for: .seconds(1.5))
            if result?.id == pinned.id, outcome == .started { result = nil }
        }
    }
}

struct QuickActionsEditor: View {
    @Environment(QuickActionsStore.self) private var actions
    @Environment(\.dismiss) private var dismiss
    @State private var query = ""
    @State private var loading = true

    private func reload() async {
        loading = true
        await actions.fetchActions()
        loading = false
    }

    private func move(_ id: String, by delta: Int) {
        guard let i = actions.pinned.firstIndex(where: { $0.id == id }), actions.pinned.indices.contains(i + delta) else { return }
        actions.move(from: IndexSet(integer: i), to: delta > 0 ? i + 2 : i - 1)
    }

    var body: some View {
        NavigationStack {
            List {
                Group {
                    if !actions.pinned.isEmpty {
                        Section {
                            ForEach(actions.pinned) { pinned in
                                Toggle(isOn: Binding(get: { pinned.askFirst }, set: { actions.setAskFirst(pinned.id, $0) })) {
                                    VStack(alignment: .leading) {
                                        Text(pinned.name)
                                        Text("Ask before running").font(.caption).foregroundStyle(Color.cuebotMuted)
                                    }
                                }
                                .swipeActions(allowsFullSwipe: false) {
                                    Button("Unpin") { actions.unpin(pinned.id) }
                                }
                                .accessibilityAction(named: "Move up") { move(pinned.id, by: -1) }
                                .accessibilityAction(named: "Move down") { move(pinned.id, by: 1) }
                            }
                            .onMove { actions.move(from: $0, to: $1) }
                        } header: {
                            Text("Pinned")
                        } footer: {
                            Text("Turn this on for actions like ending a stream.")
                        }
                    }
                    Section("All actions") {
                        let enabled = actions.available.filter(\.enabled)
                        if loading {
                            ProgressView("Loading actions…")
                        } else if let error = actions.loadError {
                            Text(error).foregroundStyle(Color.cuebotBad)
                            Button("Retry") { Task { await reload() } }
                        } else if enabled.isEmpty {
                            Text("No enabled actions. On your computer, open Automation › Actions.")
                        }
                        let matches = enabled.filter {
                            enabled.count <= 20 || query.isEmpty || $0.name.localizedCaseInsensitiveContains(query)
                                || $0.group.localizedCaseInsensitiveContains(query)
                        }
                        if enabled.count > 20 {
                            TextField("Find an action", text: $query)
                            if matches.isEmpty { Text("No matching actions") }
                            if !query.isEmpty { Button("Clear search") { query = "" } }
                        }
                        ForEach(matches) { action in
                            Button {
                                actions.toggle(action)
                            } label: {
                                HStack {
                                    VStack(alignment: .leading) {
                                        Text(action.name).foregroundStyle(.primary)
                                        if !action.group.isEmpty { Text(action.group).font(.caption).foregroundStyle(Color.cuebotMuted) }
                                    }
                                    Spacer()
                                    Text(actions.isPinned(action.id) ? "Unpin" : "Pin").fixedSize()
                                }
                            }
                        }
                    }
                }
                .listRowBackground(Color.cuebotCard)
            }
            .scrollContentBackground(.hidden)
            .background(Color.cuebotGround)
            .navigationTitle("Quick actions")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) { EditButton() }
                ToolbarItem(placement: .confirmationAction) { Button("Done") { dismiss() } }
            }
            .task { await reload() }
        }
    }
}

// MARK: Number prompt

/// A validated, signed amount.
struct NumberPrompt: Identifiable {
    let id: String
    var title: String
    var message: String
    var placeholder: String
    var remaining: Double? = nil
    var done: (Double) -> Void
}

private struct NumberEntry: View {
    let prompt: NumberPrompt
    @Environment(\.verticalSizeClass) private var vertical
    @Environment(\.dismiss) private var dismiss
    @State private var text = ""
    @FocusState private var focused: Bool

    var body: some View {
        let multiplier = prompt.title == "Set multiplier"
        let value = CompanionLayout.number(text, multiplier: multiplier)
        let tooLarge = prompt.remaining.map { remaining in
            value.map { !CompanionLayout.validMinutes($0, remaining: remaining) } ?? false
        } ?? false
        let warning = tooLarge ? "Enter a smaller number." : value == nil && !text.isEmpty
            ? (multiplier ? "Enter a multiplier greater than 0." : "Enter a number.") : nil
        NavigationStack {
            Form {
                HStack {
                    TextField(prompt.placeholder, text: $text).keyboardType(.numbersAndPunctuation).focused($focused)
                    if !multiplier {
                        Button("±") { text = text.hasPrefix("-") ? String(text.dropFirst()) : "-" + text }
                            .accessibilityLabel("Change sign").buttonStyle(.bordered)
                    }
                }
                if let warning {
                    if vertical != .compact { Text(warning).foregroundStyle(Color.cuebotBad) }
                } else if let remaining = prompt.remaining, let value {
                    Text("Time left: " + SubathonTimer.format(max(0, remaining + value * 60)))
                }
                Text(prompt.message).font(.footnote)
            }
            .onAppear { focused = true }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Cancel") { dismiss() } }
                if vertical == .compact, let warning {
                    ToolbarItem(placement: .principal) {
                        Text(warning).font(.callout).foregroundStyle(Color.cuebotBad)
                    }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(prompt.title) {
                        guard let value, !tooLarge else { return }
                        prompt.done(value)
                        dismiss()
                    }.disabled(value == nil || tooLarge)
                }
            }
        }
    }
}

struct RelativeTime: View {
    let date: Date

    var body: some View {
        TimelineView(.periodic(from: .now, by: date.timeIntervalSinceNow > -60 ? 1 : 30)) { context in
            if context.date.timeIntervalSince(date) < 5 {
                Text("Just now")
            } else {
                Text(date.formatted(.relative(presentation: .numeric)))
            }
        }
    }
}
