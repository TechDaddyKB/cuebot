import CuebotKit
import SwiftUI

/// The combined chat of every connected platform, text only: a platform filter, a send box ("Send as: Broadcaster /
/// Bot", Bot only where a bot account is signed in), and per message the moderation tools each platform allows.
struct ChatTab: View {
    @Environment(ChatStore.self) private var store
    @Environment(DashboardStore.self) private var dashboard
    @State private var showingEvents = false
    @State private var keyboard = false
    @FocusState private var composing: Bool
    @State private var following = true
    @State private var reading = false
    @Environment(\.dynamicTypeSize) private var type
    @AppStorage("chat.moderationHintDismissed") private var learned = false
    @State private var acting: ChatLine?
    @AppStorage(EventsCardSettings.visibleKey) private var eventsVisible = true
    @AppStorage(EventsCardSettings.groupsKey) private var eventGroups = EventsCardSettings.defaultGroups
    @AppStorage(EventsCardSettings.expandedKey) private var eventsExpanded = false

    var body: some View {
        NavigationStack {
            ConnectionGate {
                withEvents
            }
            .navigationTitle("Chat")
            .navigationBarTitleDisplayMode(.inline)
            .sideMenuButton()
            .toolbar {
                if composing {
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Done") { composing = false }
                    }
                }
            }
            .toolbarBackground(Color.cuebotGround, for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
        }
        .sheet(item: $acting) { line in
            ModerationSheet(line: line, capabilities: store.capabilities(for: line.platform))
                .frame(maxWidth: 560)
        }
    }

    /// The events card (issue #45, from the Dashboard's live feed): beside chat when both fit, a strip above it on
    /// narrow ones; Settings hides it or chooses which events it shows.
    private var withEvents: some View {
        let events = FeedGroup.filter(dashboard.dashboard?.feed ?? [], groups: FeedGroup.parse(eventGroups))
        return GeometryReader { geo in
            let sideways = eventsVisible && !keyboard && geo.size.height < 480 && geo.size.width >= 520
            let wide = eventsVisible && !keyboard && !sideways && geo.size.width >= EventsCardSettings.wideWidth && !type.isAccessibilitySize
            let beside = wide || (sideways && eventsExpanded)
            let panel: CGFloat = sideways ? 240 : 320
            let compact = keyboard || geo.size.height < 480 || type.isAccessibilitySize
            HStack(spacing: 0) {
                VStack(spacing: 0) {
                    if eventsVisible && !beside && !compact {
                        EventsStrip(events: events, expanded: $eventsExpanded, limit: min(220, geo.size.height / 3))
                    }
                    content(folded: eventsVisible && !wide && compact, sideways: sideways, short: compact, typingSideways: keyboard && geo.size.height < 210, width: geo.size.width - (beside ? panel : 0))
                }
                if beside { EventsPanel(width: panel, events: events) }
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillShowNotification)) { _ in keyboard = true }
        .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillHideNotification)) { _ in keyboard = false }
        .sheet(isPresented: $showingEvents) {
            NavigationStack {
                EventList(events: events).padding().navigationTitle("Events")
                    .toolbar {
                        EventSettingsButton(); Button("Close") { showingEvents = false }
                    }
            }
        }
    }

    @ViewBuilder private func content(folded: Bool, sideways: Bool, short: Bool, typingSideways: Bool, width: CGFloat) -> some View {
        if store.tooOld {
            ContentUnavailableView {
                Label("Update Cuebot", systemImage: "arrow.down.circle")
            } description: {
                Text("Update Cuebot on your computer to use Chat.")
            }
        } else {
            VStack(spacing: 0) {
                if !typingSideways {
                    if store.isReconnecting { ReconnectingBar() }
                    HStack {
                        if folded {
                            Button {
                                if sideways { eventsExpanded.toggle() } else { showingEvents = true }
                            } label: {
                                HStack(spacing: 3) {
                                    Text("Events")
                                    if sideways { Image(systemName: eventsExpanded ? "chevron.left" : "chevron.right").accessibilityHidden(true) }
                                }.fixedSize().frame(minHeight: 44)
                            }
                            .accessibilityValue(sideways && eventsExpanded ? "Expanded" : "Collapsed")
                            .accessibilityIdentifier("events-toggle")
                            .padding(.leading, 8)
                        }
                        PlatformFilter()
                    }
                }
                if !learned && !short {
                    Button {
                        learned = true
                    } label: {
                        HStack {
                            Text("Tap a message to moderate"); Image(systemName: "xmark.circle")
                        }.font(.footnote).frame(minHeight: 44)
                    }.accessibilityHint("Dismiss hint")
                }
                messages
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .scrollDismissesKeyboard(.interactively)
                    .clipped()
                if let error = store.error {
                    Label(error, systemImage: "exclamationmark.triangle").font(.footnote).foregroundStyle(Color.cuebotBad).padding(.horizontal)
                }
                OutcomeLine()
                Divider()
                SendBox(inline: typingSideways || (short && width >= 610 && type <= .xLarge),
                        keyboard: keyboard, tight: short || width < 380 || type >= .xxLarge,
                        composing: $composing)
                    .layoutPriority(1)
            }
        }
    }

    @ViewBuilder private var messages: some View {
        let rows = store.visibleRows
        if !store.loaded {
            ProgressView("Loading chat…").frame(maxHeight: .infinity)
        } else if rows.isEmpty {
            VStack {
                if store.error != nil {
                    Button("Retry") {
                        store.stop(); store.resume()
                    }
                } else if let filter = store.filter {
                    Text("No messages from \(filter) yet.")
                    Button("Show all") { store.filter = nil }.frame(minHeight: 44)
                } else {
                    Text("No chat yet. New messages will appear here.")
                }
            }.frame(maxHeight: .infinity)
        } else {
            ScrollViewReader { proxy in
                List(rows) { row in
                    switch row {
                    case .message(let line):
                        Button {
                            learned = true; acting = line
                        } label: {
                            MessageText(line: line).frame(minHeight: 44).contentShape(Rectangle())
                        }
                        .listRowInsets(EdgeInsets(top: 0, leading: 12, bottom: 0, trailing: 12))
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("chat-line-\(line.id)")
                        .accessibilityHint("Moderate")
                        .listRowBackground(Color.cuebotGround)
                    case .notice(_, _, _, let text):
                        Text(text).font(.footnote.italic()).foregroundStyle(Color.cuebotMuted)
                            .listRowBackground(Color.cuebotGround)
                    }
                }
                .listStyle(.plain)
                .scrollContentBackground(.hidden)
                .defaultScrollAnchor(.bottom)
                .onScrollGeometryChange(for: Bool.self) { geo in
                    geo.visibleRect.maxY >= geo.contentSize.height - 16
                } action: { _, atBottom in
                    if reading || atBottom { following = atBottom }
                }
                .onScrollPhaseChange { _, phase in
                    reading = phase == .interacting || phase == .decelerating
                }
                .onChange(of: store.filter) {
                    following = true; if let last = rows.last { proxy.scrollTo(last.id, anchor: .bottom) }
                }
                .onChange(of: rows.last?.id, initial: true) { _, last in
                    if following, let last { proxy.scrollTo(last, anchor: .bottom) }
                }
                .overlay(alignment: .bottom) {
                    if !following, let last = rows.last {
                        Button("Jump to latest") {
                            proxy.scrollTo(last.id, anchor: .bottom); following = true
                        }
                        .buttonStyle(.borderedProminent)
                    }
                }
            }
        }
    }
}

/// One message as plain text (no links, markup or images from viewers).
private struct MessageText: View {
    let line: ChatLine

    var body: some View {
        var platform = AttributedString(String(line.platform.prefix(2)).uppercased())
        platform.foregroundColor = Color.platform(line.platform)
        platform.font = Font.footnote.bold()
        var user = AttributedString(" \(line.user): ")
        user.font = Font.body.bold()
        var text = AttributedString(line.text)
        if line.deleted {
            text.strikethroughStyle = Text.LineStyle(pattern: .solid)
            text.foregroundColor = Color.cuebotMuted
        }
        var tail = AttributedString(line.deleted ? "  (deleted)" : "")
        tail.foregroundColor = Color.cuebotMuted
        tail.font = Font.footnote.italic()
        return Text(platform + user + text + tail)
            .frame(maxWidth: .infinity, alignment: .leading)
            .contentShape(Rectangle())
    }
}

private struct PlatformFilter: View {
    @Environment(ChatStore.self) private var store

    @Environment(DashboardStore.self) private var board

    var body: some View {
        let chips = CompanionLayout.chips(
            reported: store.platforms, observed: store.rows.map(\.platform),
            senders: store.sendablePlatforms, connections: board.dashboard?.connections ?? [], selection: store.filter)
        if chips.count > 1 || store.filter != nil {
            ScrollViewReader { proxy in
                ScrollView(.horizontal) {
                    HStack(spacing: 6) {
                        Text("Show").font(.caption).id("Show")
                        ForEach([ChatStore.all] + chips, id: \.self) { name in
                            let selected = name == (store.filter ?? ChatStore.all)
                            Button {
                                store.filter = name == ChatStore.all ? nil : name
                            } label: {
                                HStack {
                                    if selected { Image(systemName: "checkmark") }
                                    Text(name)
                                }.font(.subheadline).padding(.horizontal, 10).padding(.vertical, 6)
                                    .background(selected ? Color.accentColor.opacity(0.18) : Color.cuebotCard, in: Capsule())
                                    .frame(minHeight: 44).contentShape(Rectangle())
                            }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
                        }
                    }
                }
                .onChange(of: store.filter) { proxy.scrollTo("Show", anchor: .leading) }
                .accessibilityIdentifier("chat-filter")
                .padding(.horizontal, 12)
            }
        }
    }
}

private struct OutcomeLine: View {
    @Environment(ChatStore.self) private var store
    @Environment(\.openURL) private var openURL

    var body: some View {
        if let outcome = store.outcome {
            HStack {
                Text(outcome.text).font(.footnote).foregroundStyle(outcome.ok ? Color.cuebotGood : Color.cuebotWarn)
                    .accessibilityIdentifier("chat-outcome")
                Spacer()
                if let url = outcome.websiteUrl { Button("On the website") { openURL(url) }.font(.footnote) }
                Button("OK") { store.outcome = nil }.font(.footnote).frame(minWidth: 44, minHeight: 44)
            }
            .padding(.horizontal)
            .padding(.vertical, 4)
        }
    }
}

private struct SendBox: View {
    @Environment(ChatStore.self) private var store
    let inline: Bool
    let keyboard: Bool
    let tight: Bool
    var composing: FocusState<Bool>.Binding
    private var destination: String { store.sendTo == ChatStore.all ? "All platforms" : store.sendTo }
    private var sender: String { store.sendAs == .bot ? "Bot" : "Broadcaster" }
    private var targetLabel: String { tight && store.sendTo == ChatStore.all ? "All" : destination }
    @Environment(\.dynamicTypeSize) private var type

    var body: some View {
        VStack(spacing: 0) {
            if let problem = store.sendProblem {
                Text(problem).font(.footnote).foregroundStyle(Color.cuebotBad)
            } else if store.filter != nil && store.sendTo == ChatStore.all {
                Text("Sending to all platforms").font(.footnote.weight(.semibold))
            }
            // Keep a single field alive across keyboard, rotation and panel changes.
            let layout = inline ? AnyLayout(HStackLayout(spacing: 10)) : AnyLayout(VStackLayout(spacing: 0))
            layout {
                if keyboard && type >= .xxLarge {
                    Menu {
                        targets
                    } label: {
                        Text("To: \(targetLabel) ▾").font(.footnote)
                    }.frame(minHeight: 44).accessibilityLabel("To: \(destination), Send as: \(sender)")
                } else if inline {
                    HStack { targets }.fixedSize()
                } else {
                    WrappingControls { targets }
                }
                input
            }
        }.padding(.horizontal, 12)
    }

    @ViewBuilder private var targets: some View {
        Menu {
            ForEach(store.sendTargets, id: \.self) { target in
                Button(target == ChatStore.all ? "All platforms" : target) { store.sendTo = target }
                    .accessibilityIdentifier("chat-destination-\(target)")
            }
        } label: {
            Text("To: \(targetLabel) ▾").font(.subheadline).frame(minHeight: 44)
        }.accessibilityLabel("To: \(destination)").accessibilityIdentifier("chat-send-to")
        Menu {
            Button("Broadcaster") { store.sendAs = .broadcaster }
            if store.canSendAsBot { Button("Bot") { store.sendAs = .bot } }
        } label: {
            Text("\(tight ? "As" : "Send as"): \(sender) ▾").font(.subheadline).frame(minHeight: 44)
        }.accessibilityLabel("Send as: \(sender)").accessibilityIdentifier("chat-send-as")
    }

    private var input: some View {
        @Bindable var store = store
        return HStack {
            TextField("Send a message", text: $store.draft)
                .focused(composing).textFieldStyle(.roundedBorder).submitLabel(.send).onSubmit(send)
                .accessibilityIdentifier("chat-input")
            Button(action: send) { Image(systemName: "paperplane.fill").frame(width: 44, height: 44) }
                .disabled(store.draft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || store.sending || store.sendProblem != nil)
                .accessibilityLabel("Send").accessibilityIdentifier("chat-send")
        }
    }

    private func send() {
        let message = store.draft
        Task { _ = await store.send(message) }
    }
}

/// The tools for one message and its author, each enabled as the platform allows, with the reason when it is not.
private struct ModerationSheet: View {
    let line: ChatLine
    let capabilities: PlatformCapabilities
    @Environment(ChatStore.self) private var store
    @Environment(\.dismiss) private var dismiss
    @Environment(\.openURL) private var openURL
    @State private var confirmingBan = false
    @State private var warning: String?

    var body: some View {
        NavigationStack {
            List {
                Section {
                    Text(line.text)
                    Text("\(line.platform) · \(line.userId)").font(.footnote).foregroundStyle(Color.cuebotMuted)
                }
                Section {
                    let grouped = capabilities.sharedRestriction
                    if let first = grouped.first {
                        let reason = capabilities.tool(first)
                        Text(grouped.map(\.label).joined(separator: ", ")).font(.headline)
                        Text(reason.note)
                        if grouped.contains(.delete) && !line.canDelete {
                            Text("\(line.platform) gave this message no id, so it cannot be deleted.")
                        }
                        if reason.state == .onWebsite, let url = URL(string: reason.websiteUrl), url.scheme == "https" {
                            Link("On the website", destination: url)
                        }
                    }
                    if !grouped.contains(.delete) {
                        tool(
                            .delete, enabled: line.canDelete && !line.deleted,
                            note: line.canDelete ? nil : "\(line.platform) gave this message no id, so it cannot be deleted."
                        ) { run(.delete) }
                    }
                    if !grouped.contains(.timeout) {
                        if capabilities.timeoutPresets.isEmpty {
                            tool(.timeout, label: "Timeout 10 min", id: "mod-timeout-600") { run(.timeout, seconds: 600) }
                        }
                        ForEach(capabilities.timeoutPresets) { preset in
                            tool(
                                .timeout, label: "Timeout \(preset.label)", id: "mod-timeout-\(preset.requestedSeconds)",
                                note: preset.note.isEmpty ? nil : preset.note
                            ) { run(.timeout, seconds: preset.requestedSeconds) }
                        }
                    }
                    if !grouped.contains(.unban) { tool(.unban) { run(.unban) } }
                    if !grouped.contains(.warn) { tool(.warn) { warning = "" } }
                    if !grouped.contains(.ban) { tool(.ban) { confirmingBan = true } }
                }
            }
            .navigationTitle(line.user)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Close") { dismiss() } } }
            .confirmationDialog("Ban \(line.user)?", isPresented: $confirmingBan, titleVisibility: .visible) {
                Button("Cancel", role: .cancel) {}
                Button("Ban", role: .destructive) { run(.ban) }
            } message: {
                Text("They won’t be able to chat on \(line.platform) until you unban them.")
            }
            .alert("Warn \(line.user)", isPresented: Binding(get: { warning != nil }, set: { if !$0 { warning = nil } })) {
                TextField(
                    "Warning",
                    text: Binding(
                        get: { warning ?? "" },
                        set: { value in
                            warning = capabilities.tool(.warn).maxReasonLength.map { String(value.prefix($0)) } ?? value
                        }))
                Button("Warn") { run(.warn, reason: warning) }
                Button("Cancel", role: .cancel) { warning = nil }
            } message: {
                Text(capabilities.tool(.warn).note)
            }
        }
    }

    @ViewBuilder
    private func tool(
        _ action: ModAction, label: String? = nil, id: String? = nil, enabled: Bool = true, note: String? = nil,
        run: @escaping () -> Void
    ) -> some View {
        let capability = capabilities.tool(action)
        VStack(alignment: .leading, spacing: 2) {
            HStack {
                Button(label ?? action.label, role: action == .ban ? .destructive : nil, action: run)
                    .disabled(!(capability.canRun && enabled))
                    .accessibilityIdentifier(id ?? "mod-\(action.rawValue)")
                if capability.state == .onWebsite, let url = URL(string: capability.websiteUrl), url.scheme == "https" {
                    Spacer()
                    Button("On the website") { openURL(url) }.buttonStyle(.borderless)
                }
            }
            let why = note ?? ((!capability.canRun || capability.state == .closest) && !capability.note.isEmpty ? capability.note : nil)
            if let why { Text(why).font(.footnote).foregroundStyle(Color.cuebotMuted) }
        }
    }

    private func run(_ action: ModAction, seconds: Int? = nil, reason: String? = nil) {
        let store = store, line = line
        Task { await store.moderate(line, action, durationSeconds: seconds, reason: reason) }
        dismiss()
    }
}
