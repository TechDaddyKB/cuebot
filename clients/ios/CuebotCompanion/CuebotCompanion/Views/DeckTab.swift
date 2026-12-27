import CuebotKit
import SwiftUI

struct DeckTab: View {
    @Environment(DeckStore.self) private var deck
    @Environment(ConnectionStore.self) private var connection
    @State private var hint = 0
    @Environment(\.dynamicTypeSize) private var type
    @State private var availableWidth: CGFloat = 375
    @State private var pairing = false
    @Environment(\.verticalSizeClass) private var vertical
    @State private var streamMode = false
    @Environment(SideMenu.self) private var menu

    /// Light or dark to match the deck's own background, so titles and bars stay readable on it.
    private var deckScheme: ColorScheme? {
        guard connection.status != nil, let view = deck.view, let color = HexColor(view.background) else { return nil }
        return color.isDark ? .dark : .light
    }

    var body: some View {
        NavigationStack {
            ConnectionGate {
                content
            }
            .navigationTitle(deck.decks.count > 1 ? "" : deck.view?.name ?? "Deck")
            .navigationBarTitleDisplayMode(.inline)
            .sideMenuButton()
            .toolbar { if !streamMode { toolbar } }
            .toolbar(streamMode ? .hidden : .automatic, for: .navigationBar, .tabBar)
            .toolbarBackground(Color(cuebot: deck.view?.background ?? "", fallback: .cuebotGround), for: .navigationBar)
            .toolbarColorScheme(deckScheme, for: .navigationBar, .tabBar)
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { availableWidth = $0 }
        .statusBarHidden(streamMode)
        .persistentSystemOverlays(streamMode ? .hidden : .automatic)
        .sheet(isPresented: $pairing) { PairingView() }
        .onDisappear {
            menu.hidden = false; UIApplication.shared.isIdleTimerDisabled = false
        }
        .onChange(of: deck.view == nil || connection.status == nil) { _, lost in if lost { streamMode = false } }
        .task(id: hint) {
            guard hint != 0 else { return }
            try? await Task.sleep(for: .seconds(4))
            if !Task.isCancelled { hint = 0 }
        }
        .onChange(of: streamMode) { _, on in
            hint = on ? 1 : 0
            UIApplication.shared.isIdleTimerDisabled = on
            menu.hidden = on  // stream mode hides the side menu too, pinned or not
        }
    }

    @ViewBuilder private var content: some View {
        if let view = deck.view {
            VStack(spacing: 0) {
                if deck.isReconnecting { ReconnectingBar() }
                if streamMode {
                    HStack {
                        if hint > 0 {
                            Text(
                                view.pageCount > 1
                                    ? "Hold the top-right corner to leave. Swipe to change pages." : "Hold the top-right corner to leave"
                            )
                            .font(.footnote).padding(.leading)
                        }
                        Spacer()
                        StreamModeExit(streamMode: $streamMode, hint: $hint)
                    }
                }
                if let error = deck.pageError { Text(error) }
                DeckGridView(view: view, streamMode: streamMode)
                    .gesture(
                        DragGesture(minimumDistance: 40).onEnded { drag in
                            guard abs(drag.translation.width) > abs(drag.translation.height) else { return }
                            Task { await deck.page(drag.translation.width < 0 ? 1 : -1) }
                        })
                if !streamMode && vertical != .compact && view.pageCount > 1 { PageBar(view: view) }
            }
            .background(Color(cuebot: view.background, fallback: .cuebotGround).ignoresSafeArea())
            .overlay(alignment: .top) { NotificationBanner() }

        } else if let error = deck.decksError {
            ContentUnavailableView {
                Label("Can’t open the deck", systemImage: "square.grid.3x3")
            } description: {
                Text(deck.refused ? "The deck code changed. Pair again with a fresh code." : error)
            } actions: {
                if !deck.decks.isEmpty { Button("Back to decks") { deck.showChooser() } }
                if deck.refused { Button("Pair again") { pairing = true } } else { Button("Retry") { Task { await deck.retry() } } }
                Button("Paired Cuebots") { menu.destination = .settings }
            }
        } else if !deck.decks.isEmpty && deck.deckId == nil {
            DeckChooser().frame(maxWidth: 600)
        } else if deck.listed && deck.decks.isEmpty {
            ContentUnavailableView {
                Label("No deck turned on", systemImage: "square.grid.3x3")
            } description: {
                Text("On your computer, open Buttons › Phone & Web Decks. Click + Deck or turn on a deck.")
            } actions: {
                Button("Dashboard") { menu.destination = .dashboard }
                Button("Chat") { menu.destination = .chat }
                Button("Retry") { Task { await deck.retry() } }
            }
        } else {
            ProgressView("Loading the deck…")
        }
    }

    @ToolbarContentBuilder private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .principal) {
            if deck.decks.count > 1 {
                Menu {
                    Button("Back to decks") { deck.showChooser() }
                    ForEach(deck.decks) { summary in
                        Button {
                            deck.open(summary.id)
                        } label: {
                            if summary.id == deck.deckId { Label(summary.name, systemImage: "checkmark") } else { Text(summary.name) }
                        }
                    }
                } label: {
                    HStack(spacing: 3) {
                        if availableWidth >= 430 || type < .xxLarge {
                            Image(systemName: "square.stack").font(.footnote)
                        }
                        Text(deck.view?.name ?? "Choose deck").font(.subheadline).lineLimit(1).minimumScaleFactor(0.65)
                        Image(systemName: "chevron.down").font(.caption).accessibilityHidden(true)
                    }
                    .dynamicTypeSize(...DynamicTypeSize.xLarge)
                    .frame(maxWidth: max(84, min(300, availableWidth - (vertical == .compact ? 480 : 258))))
                }.accessibilityLabel("Choose deck")
                    .accessibilityValue(deck.view?.name ?? "")
            }
        }
        if let view = deck.view, vertical == .compact && view.pageCount > 1 {
            ToolbarItem(placement: .topBarTrailing) {
                PageBar(view: view).frame(width: 200)
            }
        }
        if deck.view != nil {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    streamMode = true
                } label: {
                    HStack(spacing: 4) {
                        if availableWidth >= 430 || type < .xxLarge {
                            Image(systemName: "rectangle.inset.filled").accessibilityHidden(true)
                        }
                        Text("Stream mode").font(.subheadline).lineLimit(1).minimumScaleFactor(0.85)
                    }
                    .accessibilityLabel("Stream mode")
                }
                .accessibilityHint("Hold the top-right corner to leave")
            }
        }
    }
}

struct DeckChooser: View {
    @Environment(DeckStore.self) private var deck

    var body: some View {
        List {
            if deck.removed { Text("This deck is off or was removed.") }
            ForEach(deck.decks) { summary in
                Button {
                    deck.open(summary.id)
                } label: {
                    VStack(alignment: .leading) {
                        Text(summary.name).font(.headline)
                        Text("\(summary.columns) × \(summary.rows)" + (summary.pageCount > 1 ? ", \(summary.pageCount) pages" : ""))
                            .font(.subheadline).foregroundStyle(.secondary)
                    }
                }
            }
        }
        .navigationTitle("Choose a deck")
    }
}

struct PageBar: View {
    @Environment(DeckStore.self) private var deck
    let view: DeckView

    var body: some View {
        HStack {
            Button {
                Task { await deck.page(-1) }
            } label: {
                Image(systemName: "chevron.left").frame(width: 44, height: 44)
            }
            .accessibilityLabel("Previous page")
            Spacer()
            let count = "\(view.page + 1) of \(view.pageCount)"
            let label = view.pageName.isEmpty ? "Page \(count)" : "\(view.pageName) · \(count)"
            ViewThatFits(in: .horizontal) {
                Text(label).fixedSize()
                Text(count).fixedSize()
                Text("\(view.page + 1)/\(view.pageCount)").minimumScaleFactor(0.7)
            }
            .lineLimit(1)
            .font(.footnote.monospacedDigit())
            .accessibilityLabel(label)
            Spacer()
            Button {
                Task { await deck.page(1) }
            } label: {
                Image(systemName: "chevron.right").frame(width: 44, height: 44)
            }
            .accessibilityLabel("Next page")
        }
        .padding(.horizontal, 4)
    }
}

/// Press and hold the top-right corner for a second to leave stream mode.
struct StreamModeExit: View {
    @Binding var streamMode: Bool
    @Binding var hint: Int

    var body: some View {
        Image(systemName: "arrow.down.right.and.arrow.up.left").opacity(0.65)
            .frame(width: 64, height: 64)
            .contentShape(Rectangle())
            .onLongPressGesture(minimumDuration: 1) { streamMode = false }
            .onTapGesture { hint += 1 }
            .accessibilityLabel("Leave stream mode")
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { streamMode = false }
    }
}

struct NotificationBanner: View {
    @Environment(DeckStore.self) private var deck

    var body: some View {
        if let note = deck.notification {
            VStack(alignment: .leading, spacing: 2) {
                Text(note.title).font(.headline)
                if !note.description.isEmpty { Text(note.description).font(.subheadline) }
            }
            .padding(12)
            .frame(maxWidth: 480, alignment: .leading)
            .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 12))
            .padding()
            .onTapGesture { deck.dismissNotification() }
            .transition(.move(edge: .top).combined(with: .opacity))
            .accessibilityAddTraits(.isStaticText)
        }
    }
}
