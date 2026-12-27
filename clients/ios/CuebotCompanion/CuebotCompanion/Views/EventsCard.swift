import CuebotKit
import SwiftUI

/// The Chat page's events card settings (per device, in UserDefaults).
enum EventsCardSettings {
    static let visibleKey = "eventsCard.visible"
    static let groupsKey = "eventsCard.groups"
    static let expandedKey = "eventsCard.expanded"
    static let defaultGroups = FeedGroup.encode(FeedGroup.defaults)
    /// From this width the card (320pt) sits beside chat instead of above it: only when chat still gets 480pt next to
    /// it (iPad in landscape, a large iPad upright). Narrower, chat and its "Send as" row would be squeezed.
    static let wideWidth: CGFloat = 320 + 480
}

/// The events card beside chat (wide screens): every recent event, newest first.
struct EventsPanel: View {
    var width: CGFloat = 320
    let events: [FeedItem]

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Label("Events", systemImage: "party.popper").font(.headline)
                Spacer()
                EventSettingsButton()
                if width >= 320 && !events.isEmpty { Text("\(events.count)").font(.footnote).foregroundStyle(Color.cuebotMuted) }
            }
            EventList(events: events, narrow: width < 320)
            Spacer(minLength: 0)
        }
        .padding(12)
        .frame(width: width - 16)
        .frame(maxHeight: .infinity, alignment: .top)
        .background(Color.cuebotCard, in: RoundedRectangle(cornerRadius: 16))
        .padding(8)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("events-card")
    }
}

/// The events card above chat (narrow screens): one line with the newest event, opened to a short list with a tap.
struct EventsStrip: View {
    let events: [FeedItem]
    @Binding var expanded: Bool
    let limit: CGFloat
    @AppStorage(EventsCardSettings.groupsKey) private var groups = EventsCardSettings.defaultGroups
    @Environment(DashboardStore.self) private var board

    private var emptyTitle: String {
        if FeedGroup.parse(groups).isEmpty { return "No event types selected" }
        return board.tooOld || board.error != nil ? "Events unavailable" : "No events yet"
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 0) {
                Button {
                    expanded.toggle()
                } label: {
                    HStack(spacing: 8) {
                        Image(systemName: "party.popper").foregroundStyle(.tint)
                        Text("Events").font(.subheadline.weight(.semibold))
                        Text(expanded ? "" : events.first.map { EventRow.summary($0) } ?? emptyTitle)
                            .font(.footnote).foregroundStyle(Color.cuebotMuted).lineLimit(1)
                        Spacer(minLength: 4)
                        Image(systemName: expanded ? "chevron.up" : "chevron.down").foregroundStyle(Color.cuebotMuted)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 8)
                    .frame(minHeight: 44)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("events-toggle")
                .accessibilityValue(expanded ? "Expanded" : "Collapsed")
                EventSettingsButton()
            }
            if expanded {
                EventList(events: events)
                    .frame(maxHeight: limit)
                    .padding(.horizontal, 12)
                    .padding(.bottom, 8)
            }
        }
        .background(Color.cuebotCard, in: RoundedRectangle(cornerRadius: 12))
        .padding(.horizontal, 8)
        .padding(.vertical, 4)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("events-card")
    }
}

struct EventList: View {
    @AppStorage(EventsCardSettings.groupsKey) private var groups = EventsCardSettings.defaultGroups
    @Environment(SideMenu.self) private var menu
    @Environment(DashboardStore.self) private var board
    @Environment(\.dismiss) private var dismissIfNeeded
    let events: [FeedItem]
    var narrow = false

    var body: some View {
        if FeedGroup.parse(groups).isEmpty {
            Text("No event types selected")
            Button("Choose event types") {
                dismissIfNeeded(); menu.eventsRequested = true; menu.destination = .settings
            }
        } else if events.isEmpty {
            Text(board.tooOld || board.error != nil ? "Events unavailable" : "No events yet")
                .font(.footnote).foregroundStyle(Color.cuebotMuted)
                .accessibilityIdentifier("events-empty")
        } else {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(events.enumerated()), id: \.offset) { index, item in
                        EventRow(item: item, narrow: narrow).accessibilityIdentifier("event-\(index)")
                        Divider()
                    }
                }
            }
        }
    }
}

/// One event: platform, what happened (with the name), its type, the amount and when.
private struct EventRow: View {
    let item: FeedItem
    let narrow: Bool

    /// What happened: Cuebot's title ("ann cheered 500 bits"), else who and what.
    static func summary(_ item: FeedItem) -> String {
        let text = headline(item)
        if item.amount.isEmpty || text.localizedCaseInsensitiveContains(item.amount) { return text }
        return item.amount + " · " + text
    }

    static func headline(_ item: FeedItem) -> String {
        if !item.title.isEmpty { return item.title }
        return [item.user, FeedGroup.kindLabel(item.kind).lowercased()].filter { !$0.isEmpty }.joined(separator: " ")
    }

    var body: some View {
        HStack(alignment: .top, spacing: 8) {
            PlatformIcon(platform: item.platform)
            VStack(alignment: .leading, spacing: 2) {
                Text(narrow ? Self.summary(item) : Self.headline(item)).font(.subheadline.weight(.semibold)).fixedSize(horizontal: false, vertical: true)
                if !item.detail.isEmpty { Text(item.detail).font(.footnote) }
                let about = [item.platform, FeedGroup.kindLabel(item.kind), item.isTest ? "TEST" : ""].filter { !$0.isEmpty }.joined(
                    separator: " · ")
                if !about.isEmpty { Text(about).font(.caption2).foregroundStyle(Color.cuebotMuted) }
                if narrow, let date = FeedCard.date(item.time) {
                    RelativeTime(date: date).font(.caption2).foregroundStyle(Color.cuebotMuted)
                }
            }
            if !narrow {
                Spacer(minLength: 4)
                VStack(alignment: .trailing, spacing: 2) {
                    if !item.amount.isEmpty { Text(item.amount).font(.footnote.weight(.semibold)) }
                    if let date = FeedCard.date(item.time) { RelativeTime(date: date).font(.caption2).foregroundStyle(Color.cuebotMuted) }
                }
            }
        }
        .padding(.vertical, 6)
        .accessibilityElement(children: .combine)
    }
}

struct EventSettingsButton: View {
    @Environment(SideMenu.self) private var menu
    var body: some View {
        Button {
            menu.eventsRequested = true; menu.destination = .settings
        } label: {
            Image(systemName: "slider.horizontal.3").frame(width: 44, height: 44)
        }.accessibilityLabel("Choose event types")
    }
}
