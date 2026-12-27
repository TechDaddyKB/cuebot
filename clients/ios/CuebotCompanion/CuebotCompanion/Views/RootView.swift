import CuebotKit
import SwiftUI

struct RootView: View {
    @Environment(PairedCuebots.self) private var paired
    @Environment(ConnectionStore.self) private var connection
    @Environment(DeckStore.self) private var deck
    @Environment(DashboardStore.self) private var dashboard
    @Environment(ChatStore.self) private var chat
    @Environment(ProfileStore.self) private var profiles
    @Environment(QuickActionsStore.self) private var quickActions
    @Environment(ApprovalsStore.self) private var approvals
    @Environment(ModStore.self) private var mods
    @Environment(RequestAlerts.self) private var alerts
    @Environment(\.scenePhase) private var scenePhase
    @State private var tab = UITestSupport.initialTab ?? .deck
    @State private var menu = SideMenu()
    @State private var eligibleForTabletDefault = false
    @AppStorage(SideMenu.pinnedKey) private var keepMenuOpen = false
    @Environment(\.horizontalSizeClass) private var sizeClass

    enum Tab: Hashable, CaseIterable {
        case deck, dashboard, chat, mods, settings

        var title: String {
            switch self {
            case .deck: "Deck"
            case .dashboard: "Dashboard"
            case .chat: "Chat"
            case .mods: "Mods"
            case .settings: "Settings"
            }
        }

        var symbol: String {
            switch self {
            case .deck: "square.grid.3x3.fill"
            case .dashboard: "gauge.with.dots.needle.50percent"
            case .chat: "bubble.left.and.bubble.right"
            case .mods: "person.2"
            case .settings: "gearshape"
            }
        }
    }

    /// "Keep menu open" pins the menu beside the page where there is room for it (a regular width: iPad, or a large
    /// iPhone turned sideways); elsewhere the hamburger opens it.
    private var pinned: Bool { keepMenuOpen && sizeClass == .regular && !menu.hidden }

    @AppStorage(AppAppearance.storageKey) private var appearance = AppAppearance.system.rawValue

    // Apply the deck scheme to the presentation, including the status bar and pinned menu.
    private var pageScheme: ColorScheme? {
        guard tab == .deck, connection.status != nil, let view = deck.view, let fill = HexColor(view.background) else {
            return AppAppearance(rawValue: appearance)?.colorScheme
        }
        return fill.isDark ? .dark : .light
    }

    var body: some View {
        GeometryReader { geo in
            HStack(spacing: 0) {
                if pinned {
                    SideMenuList(selection: $tab).frame(width: geo.size.width < 840 ? 112 : 220)
                    Divider().ignoresSafeArea()
                }
                section
                    .environment(\.sideMenuPinned, pinned)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            .overlay(alignment: .leading) {
                if menu.isOpen && !pinned && !menu.hidden {
                    ZStack(alignment: .leading) {
                        Color.black.opacity(0.35).ignoresSafeArea()
                            .onTapGesture { menu.close() }
                            .accessibilityLabel("Close menu")
                            .accessibilityAddTraits(.isButton)
                            .accessibilityAction { menu.close() }
                        SideMenuList(selection: $tab)
                            .frame(width: min(320, geo.size.width - 48))
                            .transition(.move(edge: .leading))
                    }
                    .accessibilityAction(.escape) { menu.close() }
                }
            }
        }
        .preferredColorScheme(pageScheme)
        .environment(menu)
        .onChange(of: pinned) { menu.close() }
        .onChange(of: menu.destination) { _, next in
            if let next { tab = next; menu.destination = nil; menu.close() }
        }
        .onAppear {
            eligibleForTabletDefault = paired.all.isEmpty && mods.memberships.all.isEmpty
        }
        .onChange(of: paired.all.isEmpty && mods.memberships.all.isEmpty) { wasEmpty, empty in
            if eligibleForTabletDefault && wasEmpty && !empty && UIDevice.current.userInterfaceIdiom == .pad
                && UserDefaults.standard.object(forKey: SideMenu.pinnedKey) == nil
            {
                keepMenuOpen = true
            }
        }
        // Again after a profile switch: the deck and dashboard belong to the profile that is open.
        .task(id: [paired.revision, profiles.switchCount, menu.retry]) {
            deck.pause()
            await connection.connect()
            guard !Task.isCancelled else { return }
            quickActions.load(cuebotId: paired.activeId, client: connection.client)
            dashboard.onActionsChanged = { [quickActions] fresh in await quickActions.sync(fresh: fresh) }
            dashboard.onProfilesChanged = { [profiles] in await profiles.refresh() }
            async let decks: Void = deck.load(client: connection.client, computer: paired.activeId)
            async let board: Void = dashboard.load(client: connection.client, computer: paired.activeId)
            async let personas: Void = profiles.load(client: connection.client)
            async let chatLines: Void = chat.load(client: connection.client, computer: paired.activeId)
            _ = await (decks, board, personas, chatLines)
        }
        // The approval queue, checked while the app is in front on any page (not only Mods), so the menu's Mods badge
        // and the notifications are current, as on Android.
        .task(id: ApprovalsKey(client: connection.client.map(ObjectIdentifier.init), active: scenePhase == .active)) {
            guard scenePhase == .active else { return }
            await approvals.poll(connection)
        }
        .onChange(of: alerts.openModsCount) {
            menu.close()
            if alerts.openApprovals, case .portal = mods.state { mods.home() }
            tab = .mods
        }
        .onChange(of: scenePhase) { _, phase in
            mods.foreground = phase == .active
            switch phase {
            case .active:
                deck.resume()
                dashboard.resume()
                chat.resume()
                Task { await profiles.refresh() }
                Task { await connection.check() }
            case .background:
                deck.pause()  // no background networking in v1
                dashboard.stop()
                chat.stop()
            default:
                break
            }
        }
    }
}

extension RootView {
    fileprivate struct ApprovalsKey: Equatable {
        let client: ObjectIdentifier?
        let active: Bool
    }

    /// The section on screen. Only that one is built: the stores keep each section's data while it is away.
    @ViewBuilder fileprivate var section: some View {
        switch tab {
        case .deck: DeckTab()
        case .dashboard: DashboardTab()
        case .chat: ChatTab()
        case .mods: ModsTab()
        case .settings: SettingsTab()
        }
    }
}

/// Shown instead of a tab's content when there is nothing to talk to yet, or Cuebot cannot be reached.
struct ConnectionGate<Content: View>: View {
    private static var demoURL: URL { URL(string: "https://cuebot-test.techdaddydigital.com/")! }
    private static var getCuebotURL: URL { URL(string: "https://techdaddydigital.com/cuebot/")! }

    @Environment(ConnectionStore.self) private var connection
    @ViewBuilder var content: () -> Content
    @State private var pairing = false
    @State private var joining = false
    @Environment(\.verticalSizeClass) private var vertical
    @Environment(\.dynamicTypeSize) private var textSize
    private var titleBesideActions: Bool { vertical == .compact && textSize.isAccessibilitySize }

    private var welcome: some View {
        Text("Use your phone as a remote").font(.title2.bold()).fixedSize(horizontal: false, vertical: true)
    }
    @Environment(ModStore.self) private var mods
    @Environment(SideMenu.self) private var menu

    var body: some View {
        Group { gate }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Color.cuebotGround.ignoresSafeArea())
            .sheet(isPresented: $pairing) { PairingView() }
            .sheet(isPresented: $joining) { JoinSheet() }
    }

    @ViewBuilder private var gate: some View {
        switch connection.state {
        case .unpaired:
            SetupColumns {
                if !titleBesideActions { welcome }
                Text("Pair only with your own Cuebot. A paired device has full control.").fixedSize(horizontal: false, vertical: true)
                Button("Pair a Cuebot") { pairing = true }.buttonStyle(.borderedProminent).accessibilityIdentifier("gate-pair")
                Text("Helping a streamer? Use their invite.")
                Button("Join with an invite") { joining = true }.buttonStyle(.bordered).accessibilityIdentifier("gate-join")
                if !mods.memberships.all.isEmpty { Button("Open my streams") { menu.destination = .mods } }
                Link("Try a demo Cuebot", destination: Self.demoURL).accessibilityIdentifier("gate-demo")
                Link("Get Cuebot", destination: Self.getCuebotURL).accessibilityIdentifier("gate-get-cuebot")
            } help: {
                if titleBesideActions { welcome }
                PairHelp()
            }
        case .unauthorized:
            ContentUnavailableView {
                Label("Pair again", systemImage: "key.slash")
            } description: {
                Text("\(connection.endpoint?.name ?? "Cuebot") no longer accepts this pairing. Scan a fresh code from your computer.")
            } actions: {
                Button("Pair again") { pairing = true }
                    .buttonStyle(.borderedProminent)
                    .accessibilityIdentifier("gate-pair-again")
                Button("Paired Cuebots") { menu.destination = .settings }
            }
        case .unreachable(let message):
            UnreachableCard(message: message)
        case .checking: ProgressView("Checking connection…")
        case .online:
            content()
        }
    }
}

struct SetupColumns<Actions: View, Help: View>: View {
    @ViewBuilder var actions: () -> Actions
    @ViewBuilder var help: () -> Help
    var body: some View {
        GeometryReader { geo in
            let wide = geo.size.width >= 840 || (geo.size.height < 480 && geo.size.width >= 600)
            ScrollView {
                let layout =
                    wide ? AnyLayout(HStackLayout(alignment: .top, spacing: 24)) : AnyLayout(VStackLayout(alignment: .leading, spacing: 20))
                layout {
                    VStack(alignment: .leading, spacing: 10) { actions() }.frame(maxWidth: .infinity, alignment: .leading)
                    VStack(alignment: .leading, spacing: 10) { help() }.frame(maxWidth: .infinity, alignment: .leading)
                }
                .lineLimit(nil)
                .fixedSize(horizontal: false, vertical: true)
                .controlSize(.large)
                .frame(maxWidth: wide ? 880 : 480, minHeight: max(0, geo.size.height - 32), alignment: geo.size.height < 480 ? .top : .center)
                .padding(16).frame(maxWidth: .infinity)
            }
        }
    }
}

struct PairHelp: View {
    var body: some View {
        Text(
            "On your computer, open Buttons › Pair the Cuebot phone app. Under Phone app and REST API › Pair a phone, turn on Show pairing code. Scan it here. Keep the code off stream."
        )
        Text("Use the same home network as your computer.").font(.callout.bold())
        DisclosureGroup("Can’t find the code?") {
            Text(
                "Open Connect › Servers. If Servers is hidden, click Show 1 more. Open Phone app and REST API. Older versions call it REST API. Choose your home network under Address or click Refresh. Follow any orange instructions."
            )
            NetworkChecks()
        }
    }
}

struct NetworkChecks: View {
    var endpoint: CuebotEndpoint? = nil
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Open Cuebot on your computer. Connect both devices to the same home network.")
            Text("Allow Local Network for Cuebot Companion.")
            Text(
                "On a trusted network, open Connect › Servers › Network and security. Turn on Allow LAN connections. If Servers is hidden, click Show 1 more."
            )
            Text(
                "Turn on Phone app and REST API and HTTP server. If HTTP server is hidden, click Show … more settings. Check both Address fields. 127.0.0.1 only works on the computer. Use the computer’s home network address or 0.0.0.0 for all interfaces. Click Apply and restart servers. This briefly interrupts connected tools."
            )
            Text("Check that the firewall allows the API and deck ports on your home network. The defaults are 7475 and 7474.")
            if let endpoint { Text(verbatim: "API \(endpoint.apiPort) · Deck \(endpoint.httpPort)") }
            Link("Troubleshooting", destination: URL(string: "https://techdaddykb.github.io/cuebot/guides/help/troubleshooting/")!)
        }.font(.callout)
    }
}

struct UnreachableCard: View {
    @Environment(ConnectionStore.self) private var connection
    @Environment(SideMenu.self) private var menu
    let message: String
    var body: some View {
        SetupColumns {
            Text("Can’t reach \(connection.endpoint?.name ?? "Cuebot")").font(.title2.bold())
            if let endpoint = connection.endpoint { Text(verbatim: "Tried \(endpoint.apiBase.absoluteString)").font(.callout.monospaced()) }
            Text(message)
            Button("Retry") { menu.retry += 1 }.buttonStyle(.borderedProminent)
            Button("Paired Cuebots") { menu.destination = .settings }
            Button("Device settings") {
                if let url = URL(string: UIApplication.openSettingsURLString) { UIApplication.shared.open(url) }
            }
        } help: {
            NetworkChecks(endpoint: connection.endpoint)
        }
    }
}

/// The thin "Reconnecting…" bar over a live view.
struct ReconnectingBar: View {
    var body: some View {
        HStack(spacing: 8) {
            ProgressView().controlSize(.small)
            Text("Reconnecting…").font(.footnote.weight(.medium))
        }
        .padding(.vertical, 4)
        .frame(maxWidth: .infinity)
        .background(Color.cuebotWarn, ignoresSafeAreaEdges: [])
        .foregroundStyle(.black)  // black on Cuebot's amber reads in light and dark
    }
}

extension Color {
    /// A Cuebot color string, or `fallback` when it is empty or not understood.
    init(cuebot text: String, fallback: Color) {
        if let c = HexColor(text) { self = Color(.sRGB, red: c.red, green: c.green, blue: c.blue, opacity: c.alpha) } else { self = fallback }
    }
}
