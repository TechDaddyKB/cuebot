import SwiftUI

/// The side menu that replaced the tab bar (issue #45): the hamburger in each section's navigation bar opens it, and
/// choosing a section closes it. "Keep menu open" (Settings) pins it beside the page on wide screens (iPad, or a large
/// iPhone turned sideways).
@MainActor @Observable
final class SideMenu {
    nonisolated static let pinnedKey = "menu.pinned"

    var destination: RootView.Tab?
    var eventsRequested = false
    var retry = 0
    var isOpen = false
    /// Stream mode hides the menu (and the pinned sidebar) with everything else.
    var hidden = false

    func open() { isOpen = true }
    func close() { isOpen = false }
}

private struct SideMenuPinnedKey: EnvironmentKey {
    static let defaultValue = false
}

extension EnvironmentValues {
    /// True where the menu is pinned open beside the page, so the sections show no hamburger.
    var sideMenuPinned: Bool {
        get { self[SideMenuPinnedKey.self] }
        set { self[SideMenuPinnedKey.self] = newValue }
    }
}

/// Adds the hamburger to a section's navigation bar (nothing while the menu is pinned).
private struct SideMenuButton: ViewModifier {
    @Environment(SideMenu.self) private var menu
    @Environment(\.sideMenuPinned) private var pinned

    @Environment(ApprovalsStore.self) private var approvals
    func body(content: Content) -> some View {
        content.toolbar {
            if !pinned {
                ToolbarItem(placement: .topBarLeading) {
                    Button {
                        menu.open()
                    } label: {
                        HStack {
                            Image(systemName: "line.3.horizontal")
                            if UIDevice.current.userInterfaceIdiom == .pad { Text("Menu") }
                            if !approvals.pending.isEmpty { Circle().fill(.red).frame(width: 9, height: 9) }
                        }.frame(minWidth: 44, minHeight: 44)
                    }
                    .accessibilityLabel(approvals.pending.isEmpty ? "Menu" : "Menu, \(approvals.pending.count) waiting in Mods")
                    .accessibilityIdentifier("menu-button")
                }
            }
        }
    }
}

extension View {
    func sideMenuButton() -> some View { modifier(SideMenuButton()) }
}

/// The sections. Each button's identifier is the section's name ("Deck", "Dashboard"...), as the tab bar's were.
struct SideMenuList: View {
    @Binding var selection: RootView.Tab
    @Environment(SideMenu.self) private var menu
    @Environment(ApprovalsStore.self) private var approvals

    var body: some View {
        GeometryReader { geo in
            ScrollView {
                VStack(alignment: .leading, spacing: 2) {
                    if geo.size.height > 300 && geo.size.width >= 150 { Text("Cuebot Companion").font(.headline).padding(10) }
                    ForEach(RootView.Tab.allCases, id: \.self) { tab in
                        Button {
                            selection = tab
                            menu.close()
                        } label: {
                            HStack {
                                if geo.size.width < 150 {
                                    VStack {
                                        Image(systemName: tab.symbol); Text(tab.title).font(.caption)
                                    }
                                } else {
                                    Label(tab.title, systemImage: tab.symbol)
                                }
                                Spacer()
                                if tab == .mods && !approvals.pending.isEmpty {
                                    Text("\(approvals.pending.count)").font(.caption.bold()).padding(.horizontal, 7).padding(.vertical, 2)
                                        .background(Color.cuebotBad, in: Capsule()).foregroundStyle(.white)
                                }
                            }
                            .padding(.horizontal, geo.size.width < 150 ? 4 : 12)
                            .frame(minHeight: 44)
                            .background(selection == tab ? Color.accentColor.opacity(0.18) : .clear, in: RoundedRectangle(cornerRadius: 10))
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel(tab == .mods && !approvals.pending.isEmpty
                            ? "Mods, \(approvals.pending.count) waiting" : tab.title)
                        .accessibilityIdentifier(tab.title)
                        .accessibilityAddTraits(selection == tab ? .isSelected : [])
                    }
                    Spacer()
                }
                .padding(.horizontal, 8)
                .frame(maxHeight: .infinity, alignment: .top)
            }
        }
        .background(Color.cuebotCard.ignoresSafeArea())
    }
}
