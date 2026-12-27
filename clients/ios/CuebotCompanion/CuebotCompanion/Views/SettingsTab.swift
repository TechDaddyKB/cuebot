import CuebotKit
import PhotosUI
import SwiftUI

struct SettingsTab: View {
    @Environment(\.dynamicTypeSize) private var type
    @Environment(SideMenu.self) private var menu
    @Environment(PairedCuebots.self) private var paired
    @Environment(ConnectionStore.self) private var connection
    @State private var pairing = false
    @State private var feedback = false
    @State private var managing: PairedCuebot?
    @State private var removing: PairedCuebot?
    @State private var renaming: PairedCuebot?
    @State private var newName = ""
    @AppStorage(AppAppearance.storageKey) private var appearance = AppAppearance.system.rawValue
    @AppStorage(EventsCardSettings.visibleKey) private var eventsVisible = true
    @AppStorage(EventsCardSettings.groupsKey) private var eventGroups = EventsCardSettings.defaultGroups
    @AppStorage(SideMenu.pinnedKey) private var keepMenuOpen = false

    var body: some View {
        NavigationStack {
            GeometryReader { geo in
                if geo.size.width >= 1000 && !type.isAccessibilitySize {
                    ScrollView {
                        HStack(alignment: .top, spacing: 20) {
                            SettingsColumn { deviceSettings(wide: true) }
                            SettingsColumn { supportSettings }
                        }.frame(maxWidth: 1100).padding().frame(maxWidth: .infinity)
                    }.buttonStyle(.bordered).toggleStyle(.switch)
                } else {
                    ScrollViewReader { proxy in
                        List {
                            Group {
                                deviceSettings(wide: false)
                                supportSettings
                            }.listRowBackground(Color.cuebotCard)
                        }.scrollContentBackground(.hidden).frame(maxWidth: 600).frame(maxWidth: .infinity)
                            .onAppear {
                                if menu.eventsRequested {
                                    proxy.scrollTo("events", anchor: .top)
                                    menu.eventsRequested = false
                                }
                            }
                    }
                }
            }
            .background(Color.cuebotGround)
            .toolbarBackground(Color.cuebotGround, for: .navigationBar)
            .navigationTitle("Settings")
            .sideMenuButton()
            .sheet(isPresented: $pairing) { PairingView() }
            .sheet(isPresented: $feedback) { FeedbackView() }
            .alert("Remove \(removing?.name ?? "Cuebot")?", isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })) {
                Button("Cancel", role: .cancel) {}
                Button("Remove", role: .destructive) { if let removing { paired.remove(removing.id) } }
            } message: {
                Text("You’ll need a fresh code to pair again.")
            }
            .alert("Rename", isPresented: Binding(get: { renaming != nil }, set: { if !$0 { renaming = nil } })) {
                TextField("Name", text: $newName)
                Button("Save") { if let renaming { paired.rename(renaming.id, to: newName) } }
                Button("Cancel", role: .cancel) {}
            }
        }
    }
}

extension SettingsTab {
    @ViewBuilder private func deviceSettings(wide: Bool) -> some View {
        Section {
            ForEach(paired.all) { entry in
                HStack {
                    Button {
                        paired.activate(entry.id)
                    } label: {
                        let layout = type >= .xxLarge ? AnyLayout(VStackLayout(alignment: .leading)) : AnyLayout(HStackLayout())
                        layout {
                            VStack(alignment: .leading) {
                                Text(entry.name).foregroundStyle(.primary)
                                Text(verbatim: "\(entry.host):\(entry.apiPort)").font(.footnote.monospaced()).foregroundStyle(Color.cuebotMuted)
                            }
                            if type < .xxLarge { Spacer() }
                            if entry.id == paired.activeId { Label("In use", systemImage: "checkmark").font(.caption).foregroundStyle(.tint) }
                        }
                    }
                    .buttonStyle(.plain).frame(maxWidth: .infinity, alignment: .leading)
                    Menu {
                        Button("Rename") {
                            newName = entry.name; renaming = entry
                        }
                        Button("Remove", role: .destructive) { removing = entry }
                    } label: {
                        Image(systemName: "ellipsis.circle").frame(width: 44, height: 44)
                    }
                    .accessibilityLabel("Manage \(entry.name)")
                }
                // The two-column ScrollView does not provide List's swipe actions.
                .simultaneousGesture(DragGesture(minimumDistance: 30).onEnded { drag in
                    if drag.translation.width < -44 && abs(drag.translation.height) < 30 {
                        managing = entry
                    }
                }, isEnabled: wide)
                .confirmationDialog(entry.name, isPresented: Binding(
                    get: { managing?.id == entry.id },
                    set: { if !$0 { managing = nil } }
                )) {
                    Button("Rename") {
                        newName = entry.name
                        renaming = entry
                    }
                    Button("Remove", role: .destructive) { removing = entry }
                }
                .swipeActions(allowsFullSwipe: false) {
                    Button("Remove", role: .destructive) { removing = entry }
                    Button("Rename") {
                        newName = entry.name
                        renaming = entry
                    }
                }
            }
            Button {
                pairing = true
            } label: {
                Label("Pair a Cuebot", systemImage: "qrcode.viewfinder")
            }
            .accessibilityIdentifier("pair-button")
        } header: {
            Text("Paired Cuebots")

        }
        Section("Appearance") {
            Picker("Appearance", selection: $appearance) {
                ForEach(AppAppearance.allCases) { Text($0.label).tag($0.rawValue) }
            }
            .pickerStyle(.segmented)
            .accessibilityIdentifier("appearance-picker")
        }
        Section {
            Toggle("Keep menu open", isOn: $keepMenuOpen).accessibilityIdentifier("menu-pinned")
        } header: {
            Text("Menu")
        } footer: {
            Text("Stays open when there’s room. Stream mode hides it.")
        }
    }
    @ViewBuilder private var supportSettings: some View {
        Section {
            Toggle("Show the events card", isOn: $eventsVisible).accessibilityIdentifier("events-visible").id("events")
            if eventsVisible {
                ForEach(FeedGroup.allCases) { group in
                    Toggle(group.label, isOn: shows(group)).accessibilityIdentifier("events-group-\(group.rawValue)")
                }
            }
        } header: {
            Text("Chat events")
        } footer: {
            Text("On this device only. Events come from all platforms.")
        }
        Section("Help and feedback") {
            Link("Troubleshooting", destination: URL(string: "https://techdaddykb.github.io/cuebot/guides/help/troubleshooting/")!)
            Button {
                feedback = true
            } label: {
                Label("Send feedback", systemImage: "bubble.left.and.exclamationmark.bubble.right")
            }
            .accessibilityIdentifier("settings-feedback")
            Link(destination: URL(string: "https://apps.apple.com/app/id6835937932?action=write-review")!) {
                Label("Rate the app", systemImage: "star")
            }
            .accessibilityIdentifier("settings-rate")
            ShareLink(
                item: URL(string: "https://techdaddydigital.com/cuebot/")!,
                message: Text("Cuebot Companion is a phone remote for Cuebot, a free stream automation app.")
            ) {
                Label("Share the app", systemImage: "square.and.arrow.up")
            }
            .accessibilityIdentifier("settings-share")
        }
        Section("About") {
            LabeledContent("App", value: Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "")
            if let status = connection.status {
                LabeledContent("Cuebot", value: status.app.version)
                LabeledContent("API", value: status.app.apiVersion)
            }
        }
    }

    /// One events card switch, kept as a list of shown groups.
    fileprivate func shows(_ group: FeedGroup) -> Binding<Bool> {
        Binding(
            get: { FeedGroup.parse(eventGroups).contains(group) },
            set: { on in
                var groups = FeedGroup.parse(eventGroups)
                if on { groups.insert(group) } else { groups.remove(group) }
                eventGroups = FeedGroup.encode(groups)
            }
        )
    }
}

/// Pairing: scan Cuebot's QR code, or type the details.
struct PairingView: View {
    @Environment(PairedCuebots.self) private var paired
    @Environment(\.dismiss) private var dismiss
    @State private var host = ""
    @State private var apiPort = "\(CuebotEndpoint.defaultApiPort)"
    @State private var httpPort = "\(CuebotEndpoint.defaultHttpPort)"
    @State private var token = ""
    @State private var deckToken = ""
    @State private var name = ""
    @State private var error: String?
    @State private var scanning = QRScannerView.isAvailable
    @State private var photo: PhotosPickerItem?

    var body: some View {
        NavigationStack {
            GeometryReader { geo in
                let split = geo.size.width >= 600 && geo.size.height < 480 || geo.size.width >= 840
                ScrollViewReader { reader in
                    ScrollView {
                        VStack(alignment: .leading, spacing: 12) {
                            if let error { Text(error).foregroundStyle(Color.cuebotBad).accessibilityIdentifier("pair-error").id("error") }
                            if !split && scanning { PairHelp() }
                            let layout = split ? AnyLayout(HStackLayout(alignment: .top, spacing: 20)) : AnyLayout(VStackLayout(spacing: 12))
                            layout {
                                VStack(alignment: .leading, spacing: 12) {
                                    if scanning {
                                        Scanner(height: min(300, geo.size.height * 0.35), accepts: Self.accepts) { pair($0) }
                                        Button("Enter the details instead") { scanning = false }
                                    } else {
                                        if !QRScannerView.isAvailable {
                                            Text("Camera access is off. Choose a picture, paste a link or enter the details.").font(.callout)
                                        }
                                        TextField("Computer address (e.g. 192.168.1.20)", text: $host)
                                            .keyboardType(.URL).textInputAutocapitalization(.never).autocorrectionDisabled()
                                            .accessibilityIdentifier("pair-host")
                                        LabeledContent("API port") { TextField("API port", text: $apiPort).keyboardType(.numberPad) }
                                        LabeledContent("Deck port") { TextField("Deck port", text: $httpPort).keyboardType(.numberPad) }
                                        SecureField("API token", text: $token).accessibilityIdentifier("pair-token")
                                        SecureField("Deck token (if Cuebot shows one)", text: $deckToken)
                                        TextField("Name (optional)", text: $name)
                                        if QRScannerView.isAvailable { Button("Scan the QR code instead") { scanning = true } }
                                    }
                                }.textFieldStyle(.roundedBorder).frame(maxWidth: .infinity)
                                VStack(alignment: .leading, spacing: 12) {
                                    PhotosPicker(selection: $photo, matching: .images) {
                                        Label("Choose a picture", systemImage: "photo")
                                    }.accessibilityIdentifier("pair-photo")
                                    Button {
                                        pasteLink()
                                    } label: {
                                        Label("Paste a pairing link", systemImage: "doc.on.clipboard")
                                    }
                                    .accessibilityIdentifier("pair-paste")
                                    if split || !scanning { PairHelp() }
                                }.frame(maxWidth: .infinity, alignment: .leading)
                            }
                        }.buttonStyle(.bordered).padding().frame(maxWidth: split ? 880 : 540).frame(maxWidth: .infinity)
                    }
                    .onChange(of: error) { _, value in
                        if let value { reader.scrollTo("error", anchor: .top); AccessibilityNotification.Announcement(value).post() }
                    }
                }
            }
            .onChange(of: photo) { _, item in
                guard let item else { return }
                Task {
                    defer { photo = nil }
                    guard let data = try? await item.loadTransferable(type: Data.self) else {
                        error = "That photo could not be opened."
                        return
                    }
                    let codes = QRImageReader.codes(in: data)
                    guard let code = codes.first(where: Self.accepts) ?? codes.first else {
                        error = "No QR code found. Choose a picture that shows the whole code."
                        return
                    }
                    pair(code)
                }
            }
            .scrollContentBackground(.hidden)
            .background(Color.cuebotGround)
            .navigationTitle("Pair a Cuebot")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Cancel") { dismiss() } }
                if !scanning {
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Pair") { pairManually() }
                            .disabled(host.trimmingCharacters(in: .whitespaces).isEmpty)
                            .accessibilityIdentifier("pair-confirm")
                    }
                }
            }
        }
    }

    nonisolated private static func accepts(_ text: String) -> Bool { (try? PairingLink.parse(text)) != nil }

    private func pair(_ link: String) {
        do {
            paired.pair(try PairingLink.parse(link))
            dismiss()
        } catch {
            self.error = Self.describe(error)
        }
    }

    private func pasteLink() {
        let board = UIPasteboard.general
        guard let text = board.url?.absoluteString ?? board.string, !text.isEmpty else {
            error = "Copy the pairing link from Cuebot, then try again."
            return
        }
        pair(text.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    private func pairManually() {
        let text = host.trimmingCharacters(in: .whitespacesAndNewlines)
        if text.lowercased().hasPrefix("cuebot://") {
            pair(text)
            return
        }
        guard let api = Int(apiPort), let http = Int(httpPort), (1...65535).contains(api), (1...65535).contains(http) else {
            error = "The ports must be numbers between 1 and 65535."
            return
        }
        guard !token.trimmingCharacters(in: .whitespaces).isEmpty else {
            error = "Enter the API token Cuebot shows."
            return
        }
        paired.pair(
            CuebotEndpoint(
                name: name.isEmpty ? "Cuebot" : name, host: text, apiPort: api, httpPort: http,
                token: token.trimmingCharacters(in: .whitespaces),
                deckToken: deckToken.isEmpty ? nil : deckToken))
        dismiss()
    }

    static func describe(_ error: Error) -> String {
        switch error as? PairingLink.Failure {
        case .notAPairingLink: "That is not a Cuebot pairing code."
        case .unsupportedVersion: "This pairing code is from a newer Cuebot. Update Cuebot Companion."
        case .missing(let field): "The pairing code has no \(field)."
        case .badPort(let field): "The pairing code's \(field) port is not valid."
        case nil: error.localizedDescription
        }
    }
}

/// Retain section labels and footers in the shared, two-column scroll view.
struct SettingsColumn<Content: View>: View {
    @ViewBuilder var content: () -> Content

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            ForEach(sections: content()) { section in
                section.header.font(.headline)
                VStack(alignment: .leading, spacing: 12) {
                    ForEach(subviews: section.content) { row in
                        row.frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                    }
                }.padding().background(Color.cuebotCard, in: RoundedRectangle(cornerRadius: 16))
                section.footer.font(.footnote).foregroundStyle(.secondary)
            }
        }.frame(maxWidth: .infinity)
    }
}
