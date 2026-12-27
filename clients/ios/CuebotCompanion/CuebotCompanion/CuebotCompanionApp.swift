import CuebotKit
import SwiftUI

@main
struct CuebotCompanionApp: App {
    @State private var paired: PairedCuebots
    @State private var connection: ConnectionStore
    @State private var deck = DeckStore()
    @State private var dashboard = DashboardStore()
    @State private var chat = ChatStore()
    @State private var profiles = ProfileStore()
    @State private var quickActions = QuickActionsStore()
    @State private var mods: ModStore
    @State private var approvals: ApprovalsStore
    @State private var alerts: RequestAlerts
    @State private var pairingError: String?
    /// A cuebot://pair link that was opened, waiting for the user to say yes (a link can come from anywhere).
    @State private var pendingPairing: CuebotEndpoint?

    init() {
        let paired = PairedCuebots()
        _paired = State(initialValue: paired)
        _connection = State(initialValue: ConnectionStore(paired: paired))
        let alerts = RequestAlerts()
        _alerts = State(initialValue: alerts)
        _mods = State(initialValue: ModStore(memberships: ModMemberships(), alerts: alerts))
        _approvals = State(initialValue: ApprovalsStore(alerts: alerts))
        UITestSupport.applyLaunchArguments(to: paired)
    }

    var body: some Scene {
        WindowGroup {
            RootView()
                .environment(paired)
                .environment(connection)
                .environment(deck)
                .environment(dashboard)
                .environment(chat)
                .environment(profiles)
                .environment(quickActions)
                .environment(mods)
                .environment(approvals)
                .environment(alerts)
                .onOpenURL { open($0) }
                .task { if let url = UITestSupport.openURL { open(url) } }
                .alert(Text(verbatim: "Pair with \(pendingPairing?.name ?? "Cuebot")?"),
                       isPresented: Binding(get: { pendingPairing != nil }, set: { if !$0 { pendingPairing = nil } }),
                       presenting: pendingPairing) { endpoint in
                    Button("Pair") { paired.pair(endpoint) }
                        .accessibilityIdentifier("link-pair")
                    Button("Cancel", role: .cancel) {
                        // Nothing to do: closing the alert clears pendingPairing, so nothing is paired.
                    }
                        .accessibilityIdentifier("link-cancel")
                } message: { endpoint in
                    Text(verbatim: "Cuebot Companion will control the Cuebot at \(endpoint.host):\(endpoint.apiPort). Pair only with your own Cuebot. A paired device has full control.")
                }
                .alert("Could not pair", isPresented: Binding(get: { pairingError != nil }, set: { if !$0 { pairingError = nil } })) {
                    Button("OK", role: .cancel) {
                        // Nothing to do: closing the alert clears the message.
                    }
                } message: {
                    Text(pairingError ?? "")
                }
        }
    }
}

extension CuebotCompanionApp {
    /// A link the app was opened with: the mod portal's sign-in coming back, or a pairing link.
    fileprivate func open(_ url: URL) {
        if url.scheme == PortalSignIn.returnScheme {
            mods.finishSignIn(url)
            return
        }
        // Ask first, as the Android app does: a link from a web page or a message could pair this phone with someone
        // else's Cuebot, or replace the token of the one already paired at that address.
        do {
            pendingPairing = try PairingLink.parse(url.absoluteString)
        } catch {
            pairingError = PairingView.describe(error)
        }
    }
}

/// Launch arguments the UI tests use: `-resetPairing` starts with nothing paired; `-pair <link>` pairs first;
/// `-tab deck|dashboard|chat|mods|settings` opens that tab; `-noNotifications` shows no notifications (and so never
/// asks for permission, which would cover the app); `-openURL <link>` handles that link as if it was opened (the
/// simulator's own URL opening is flaky under XCUITest).
enum UITestSupport {
    static var openURL: URL? {
        let args = ProcessInfo.processInfo.arguments
        guard let index = args.firstIndex(of: "-openURL"), index + 1 < args.count else { return nil }
        return URL(string: args[index + 1])
    }


    static var notificationsOff: Bool { ProcessInfo.processInfo.arguments.contains("-noNotifications") }

    static var initialTab: RootView.Tab? {
        let args = ProcessInfo.processInfo.arguments
        guard let index = args.firstIndex(of: "-tab"), index + 1 < args.count else { return nil }
        return switch args[index + 1] {
        case "dashboard": .dashboard
        case "chat": .chat
        case "settings": .settings
        case "mods": .mods
        case "deck": .deck
        default: nil
        }
    }

    @MainActor static func applyLaunchArguments(to paired: PairedCuebots) {
        let args = ProcessInfo.processInfo.arguments
        #if DEBUG
        if args.contains("-saveMenuOff") { UserDefaults.standard.set(false, forKey: SideMenu.pinnedKey) }
        if args.contains("-resetMenuChoice") { UserDefaults.standard.removeObject(forKey: SideMenu.pinnedKey) }
        if args.contains("-resetEventsChoice") { UserDefaults.standard.removeObject(forKey: EventsCardSettings.visibleKey) }
        #endif
        if args.contains("-resetPairing") { for entry in paired.all { paired.remove(entry.id) } }
        if let index = args.firstIndex(of: "-pair"), index + 1 < args.count, let endpoint = try? PairingLink.parse(args[index + 1]) {
            paired.pair(endpoint)
        }
    }
}
