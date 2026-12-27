import AuthenticationServices
import CuebotKit
import PhotosUI
import SwiftUI

/// Mods: the streamer approves mods' changes here (on the paired Cuebot), and a mod opens the portals of the streamers
/// they help (docs/design/MOD_PORTAL_PLAN.md, sections 5 and 6). Like the Android app's Mods tab.
struct ModsTab: View {
    @Environment(ModStore.self) private var store

    var body: some View {
        NavigationStack {
            Group {
                switch store.state {
                case .home: ModsHome()
                case .portal(let portal): PortalScreen(portal: portal)
                default: ModFlowView()
                }
            }
            .background(Color.cuebotGround.ignoresSafeArea())
        }
    }
}

private struct ModsHome: View {
    @Environment(ModStore.self) private var store
    @Environment(ConnectionStore.self) private var connection
    @Environment(ApprovalsStore.self) private var approvals
    @Environment(PairedCuebots.self) private var paired
    @Environment(\.dynamicTypeSize) private var type
    @State private var joining = false
    @State private var forgetting: Membership?
    @State private var renaming: Membership?
    @State private var newName = ""

    var body: some View {
        GeometryReader { geo in
            let wide = geo.size.width >= 1000 && !type.isAccessibilitySize
            if wide && !approvals.pending.isEmpty && !store.memberships.all.isEmpty {
                HStack(alignment: .top, spacing: 16) {
                    List { requests.listRowBackground(Color.cuebotCard) }
                    List { memberships.listRowBackground(Color.cuebotCard) }
                }.frame(maxWidth: 1120).frame(maxWidth: .infinity)
            } else {
                List {
                    Group {
                        requests; memberships
                    }.listRowBackground(Color.cuebotCard)
                }.frame(maxWidth: wide ? 600 : 640).frame(maxWidth: .infinity)
            }
        }
        .scrollContentBackground(.hidden)
        .navigationTitle("Mods")
        .sideMenuButton()
        .toolbarBackground(Color.cuebotGround, for: .navigationBar)
        .sheet(isPresented: $joining) { JoinSheet() }
        .alert(
            "Forget \(forgetting?.name ?? "streamer") on this phone?",
            isPresented: Binding(get: { forgetting != nil }, set: { if !$0 { forgetting = nil } })
        ) {
            Button("Forget on this phone", role: .destructive) { if let forgetting { store.forget(forgetting) } }
            Button("Cancel", role: .cancel) {}
        }
        .alert("Rename", isPresented: Binding(get: { renaming != nil }, set: { if !$0 { renaming = nil } })) {
            TextField("Name", text: $newName)
            Button("Save") { if let renaming { store.rename(renaming, to: newName) } }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("What to call this streamer's portal on this phone, for example their channel name.")
        }
    }

    @ViewBuilder private var requests: some View {
        if let notice = store.notice {
            Section {
                HStack(alignment: .top) {
                    Text(notice).font(.callout)
                    Spacer()
                    Button {
                        store.notice = nil
                    } label: {
                        Image(systemName: "xmark")
                    }.accessibilityLabel("Dismiss")
                }
            }
        }
        Section {
            if paired.active == nil {
                Text("Pair your own Cuebot to review requests.")
            } else if connection.client == nil {
                Text("Can’t check requests right now.")
            } else if let reason = approvals.unavailable {
                Text(reason)
            } else if !approvals.loaded {
                ProgressView("Checking requests…")
            } else if approvals.pending.isEmpty {
                Text("Nothing waiting")
            }
            if let message = approvals.message {
                Text(message).font(.footnote).foregroundStyle(Color.cuebotMuted).accessibilityIdentifier("approvals-message")
            }
            if connection.client != nil && approvals.unavailable == nil {
                ForEach(approvals.pending) { change in ChangeRow(change: change) }
            }
        } header: {
            Text("Waiting for your OK" + (paired.active.map { " · " + $0.name } ?? ""))
        } footer: {
            if approvals.pending.contains(where: { !$0.isRequest }) {
                Text("Unanswered mod changes expire after 7 days.")
            }
        }
    }

    @ViewBuilder private var memberships: some View {
        Section {
            ForEach(store.memberships.all) { m in
                Button {
                    store.resume(m)
                } label: {
                    VStack(alignment: .leading) {
                        Text(m.name).foregroundStyle(.primary)
                        Text(m.signedInAs).font(.footnote).foregroundStyle(Color.cuebotMuted)
                    }
                }
                .swipeActions(allowsFullSwipe: false) {
                    Button("Forget on this phone", role: .destructive) { forgetting = m }
                    Button("Rename") {
                        newName = m.name; renaming = m
                    }
                }
                .contextMenu {
                    Button("Rename") {
                        newName = m.name; renaming = m
                    }
                    Button("Forget on this phone", role: .destructive) { forgetting = m }
                }
                .accessibilityIdentifier("membership-\(m.id)")
            }
            Button {
                joining = true
            } label: {
                Label("Join with an invite", systemImage: "person.badge.plus")
            }
            .accessibilityIdentifier("join-invite")
        } header: {
            Text("Streamers you mod for")
        } footer: {
            Text("Scan the streamer’s invite or paste their link. No pairing needed.")
        }
    }
}

private struct ChangeRow: View {
    @Environment(ApprovalsStore.self) private var approvals
    @Environment(ConnectionStore.self) private var connection
    let change: PendingChange

    var body: some View {
        let conflict = approvals.conflicts.contains(change.id)
        VStack(alignment: .leading, spacing: 6) {
            Text(change.summary).font(.body.weight(.medium))
            Text(change.isRequest ? "Cuebot question" : "Mod change").font(.caption.bold())
            if change.at > 0 { RelativeTime(date: Date(timeIntervalSince1970: change.at / 1000)).font(.caption) }
            Text([change.member, change.area, change.target].filter { !$0.isEmpty }.joined(separator: " · ")).font(.footnote).foregroundStyle(
                Color.cuebotMuted)
            if conflict {
                Text("'\(change.target)' changed since \(change.member) asked. Approve anyway replaces your version.")
                    .font(.footnote).foregroundStyle(Color.cuebotWarn)
            }
            WrappingControls {
                Button { Task { await approvals.decide(change, approve: true, connection) } } label: {
                    Text(conflict ? "Approve anyway" : "Approve").frame(minWidth: 44, minHeight: 44).contentShape(Rectangle())
                }
                    .buttonStyle(.borderedProminent)
                    .accessibilityIdentifier("approve-\(change.id)")
                Button { Task { await approvals.decide(change, approve: false, connection) } } label: {
                    Text("Reject").frame(minWidth: 44, minHeight: 44).contentShape(Rectangle())
                }
                    .buttonStyle(.bordered)
                    .accessibilityIdentifier("reject-\(change.id)")
            }
        }
        .disabled(approvals.deciding.contains(change.id))
        .padding(.vertical, 4)
    }
}

/// Join by the invite's QR code (camera or a picture of it) or by pasting its link.
struct JoinSheet: View {
    @Environment(ModStore.self) private var store
    @Environment(\.dismiss) private var dismiss
    @State private var error: String?
    @State private var photo: PhotosPickerItem?

    var body: some View {
        NavigationStack {
            SetupColumns {
                if let error { Text(error).foregroundStyle(Color.cuebotBad).accessibilityIdentifier("join-error") }
                if QRScannerView.isAvailable {
                    Scanner(height: 200, accepts: { PortalTarget.parse($0) != nil }) { open($0) }
                } else {
                    Text("Camera access is off. Choose a picture or paste a link.")
                }
            } help: {
                Text("Copy the invite link the streamer sent, then tap Paste.")
                PasteButton(payloadType: String.self) { texts in Task { @MainActor in paste(texts) } }
                    .labelStyle(.titleAndIcon).accessibilityIdentifier("join-paste")
                PhotosPicker(selection: $photo, matching: .images) {
                    Label("Choose a picture", systemImage: "photo")
                }.buttonStyle(.bordered)
                Text("Scan the streamer’s invite or paste their link. No pairing needed.")
                Text("On the computer, open Chat › Mod portal › Invite a mod › Make invite link. Each invite works once for one account.").font(
                    .callout)
            }
            .onChange(of: error) { _, value in if let value { AccessibilityNotification.Announcement(value).post() } }
            .scrollContentBackground(.hidden)
            .background(Color.cuebotGround)
            .navigationTitle("Join with an invite")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Cancel") { dismiss() } } }
            .onChange(of: photo) { _, item in
                guard let item else { return }
                Task {
                    defer { photo = nil }
                    guard let data = try? await item.loadTransferable(type: Data.self) else { error = "That image could not be opened."; return }
                    let codes = QRImageReader.codes(in: data)
                    guard let code = codes.first(where: { PortalTarget.parse($0) != nil }) ?? codes.first else {
                        error = "No QR code found. Choose a picture that shows the whole code."
                        return
                    }
                    open(code)
                }
            }
        }
    }

    @Environment(SideMenu.self) private var menu
    private func open(_ link: String) {
        if link.lowercased().hasPrefix("cuebot://pair") { error = "That’s a pairing code. Ask the streamer for a mod invite."; return }
        error = store.openInvite(link)
        if error == nil { dismiss(); menu.destination = .mods }
    }

    private func paste(_ texts: [String]) {
        guard let text = texts.first?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty else {
            error = "There is no link on the clipboard. Copy the invite link the streamer sent first."
            return
        }
        open(text)
    }
}

/// Joining, signing in, and what went wrong.
private struct ModFlowView: View {
    @Environment(ModStore.self) private var store
    @Environment(\.webAuthenticationSession) private var webAuthenticationSession

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                switch store.state {
                case .busy(_, let text):
                    HStack(spacing: 12) {
                        ProgressView(); Text(text)
                    }
                case .providers(let target, let providers):
                    Text(
                        target.invite != nil
                            ? "The streamer invited you to help with their stream. Sign in so their Cuebot knows it's you. Your account is only used to recognise you; Cuebot does not post or read anything with it."
                            : "This phone's sign-in has expired. Sign in with the same account as before.")
                    ForEach(providers) { p in
                        Button {
                            store.signIn(target, p, session: webAuthenticationSession)
                        } label: {
                            Text("Sign in with \(p.name)").frame(maxWidth: .infinity)
                        }
                        .buttonStyle(.bordered)
                        .controlSize(.large)
                        .accessibilityIdentifier("provider-\(p.id)")
                    }
                case .inBrowser(let provider):
                    Text("Finish signing in with \(provider) in the browser. You come back here when it's done.")
                    Button("Cancel") { store.home() }
                case .problem(let text, let retry):
                    Text(text).foregroundStyle(Color.cuebotBad).accessibilityIdentifier("mod-problem")
                    if let retry { Button("Try again", action: retry).buttonStyle(.borderedProminent) }
                default:
                    EmptyView()
                }
            }
            .padding(24)
            .frame(maxWidth: 560, alignment: .leading)
            .frame(maxWidth: .infinity)
        }
        .navigationTitle(title)
        .navigationBarTitleDisplayMode(.inline)
        .navigationBarBackButtonHidden()
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button {
                    store.home()
                } label: {
                    Label("Back", systemImage: "chevron.backward")
                }
            }
        }
    }

    private var title: String {
        switch store.state {
        case .busy(let title, _): title
        case .providers(let target, _): target.invite != nil ? "Join as a mod" : "Sign in again"
        case .inBrowser: "Signing in"
        default: "Something went wrong"
        }
    }
}

/// The portal itself, full screen under a bar with the streamer's name.
private struct PortalScreen: View {
    @Environment(ModStore.self) private var store
    let portal: ModStore.OpenPortal
    @State private var failed: String?

    var body: some View {
        Group {
            if portal.js == nil || portal.css == nil {
                message("The streamer's Cuebot needs an update for the full mod portal. This phone stays signed in until then.")
            } else if let failed {
                message("The mod portal did not start: \(failed)")
            } else {
                PortalWebView(portal: portal, onSignOut: { store.signOut() }, onFailed: { failed = $0 })
                    .ignoresSafeArea(edges: .bottom)
                    .accessibilityIdentifier("portal-web")
            }
        }
        .safeAreaInset(edge: .top, spacing: 0) {
            if portal.reconnecting {
                HStack(spacing: 10) {
                    ProgressView()
                    Text("Reconnecting to the streamer's Cuebot…").font(.subheadline)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 16).padding(.vertical, 8)
                .background(Color.cuebotCard)
                .accessibilityIdentifier("portal-reconnecting")
            }
        }
        .navigationTitle(portal.membership.name)
        .navigationBarTitleDisplayMode(.inline)
        .toolbarBackground(Color.cuebotGround, for: .navigationBar)
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button {
                    store.home()
                } label: {
                    Label("Leave the portal", systemImage: "chevron.backward")
                }
            }
            ToolbarItem(placement: .topBarTrailing) {
                Menu {
                    Button("Sign out on this phone", role: .destructive) { store.signOut() }
                } label: {
                    Label("More", systemImage: "ellipsis.circle")
                }
            }
        }
    }

    private func message(_ text: String) -> some View {
        Text(text).padding(24).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}
