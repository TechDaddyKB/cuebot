import CuebotKit
import SwiftUI

/// The deck's grid: `columns × rows` cells with the deck's gap, as large as fit (cells stay square-ish so the layout
/// matches the desktop deck). Empty cells are left blank.
struct DeckGridView: View {
    let view: DeckView
    var streamMode = false

    var body: some View {
        GeometryReader { geometry in
            let layout = DeckLayout(size: geometry.size, rows: view.rows, columns: view.columns, gap: CGFloat(view.gap), padding: streamMode ? 8 : CompanionLayout.inset(geometry.size.width))
            ZStack(alignment: .topLeading) {
                ForEach(view.items.filter { $0.row < view.rows && $0.column < view.columns }) { item in
                    DeckButton(deckID: view.id, item: item, size: layout.cell)
                        .position(layout.center(row: item.row, column: item.column))
                }
            }
            .frame(width: geometry.size.width, height: geometry.size.height)
        }
    }
}

struct DeckButton: View {
    @Environment(DeckStore.self) private var deck
    @Environment(ConnectionStore.self) private var connection
    let deckID: String
    let item: DeckItem
    let size: CGSize
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.colorScheme) private var scheme
    @State private var pressed = false
    @State private var flash: Color?
    @State private var feedback: SensoryFeedback?
    @State private var feedbackTrigger = 0

    private var backing: Color {
        let ink = HexColor(item.titleColor) ?? HexColor(scheme == .dark ? "#fff" : "#000")!
        let ground = HexColor(deck.view?.background ?? "") ?? HexColor(scheme == .dark ? "#000" : "#fff")!
        let raised = HexColor(scheme == .dark ? "#16213a" : "#e5e5ea")!
        let fill = (HexColor(item.background) ?? raised).over(ground)
        guard let patch = ink.titlePatch(on: fill, picture: !item.backgroundImage.isEmpty) else { return .clear }
        return (patch.red == 0 ? Color.black : .white).opacity(patch.alpha)
    }

    private func fitsWithIcon(_ iconHeight: CGFloat) -> Bool {
        guard !item.title.isEmpty else { return true }
        let width = max(1, size.width - 16)
        let font = UIFont.systemFont(ofSize: 10, weight: .semibold)
        let attributes: [NSAttributedString.Key: Any] = [.font: font]
        let bounds = (item.title as NSString).boundingRect(
            with: CGSize(width: width, height: .greatestFiniteMagnitude),
            options: [.usesLineFragmentOrigin, .usesFontLeading], attributes: attributes, context: nil)
        return ceil(bounds.height) <= min(ceil(font.lineHeight * 3), size.height - iconHeight - 16)
            && item.title.split(whereSeparator: \.isWhitespace).allSatisfy {
                (String($0) as NSString).size(withAttributes: attributes).width <= width
            }
    }

    var body: some View {
        let font = max(10, min(size.width, size.height) * 0.15)
        let showIcon = fitsWithIcon(min(size.width, size.height) * (item.iconUrl.isEmpty ? 0.34 : 0.38))
        let background = Color(cuebot: item.background, fallback: .cuebotRaised)
        let titleColor = Color(cuebot: item.titleColor, fallback: .primary)
        Button {
            Task {
                let result = await deck.press(item, on: deckID)
                feedback = result == .ok ? .impact(weight: .light) : .impact(weight: .heavy)
                feedbackTrigger += 1
                if result == .ok { AccessibilityNotification.Announcement(item.accessibilityName + ", pressed").post() }
                if result == .failed {
                    UIAccessibility.post(notification: .announcement, argument: "Couldn’t confirm \(item.title). Check before trying again.")
                    withAnimation(.easeOut(duration: 0.15)) { flash = .cuebotBad }
                    withAnimation(.easeIn(duration: 0.5).delay(0.3)) { flash = nil }
                }
            }
        } label: {
            ZStack(alignment: .topTrailing) {
                RoundedRectangle(cornerRadius: min(size.width, size.height) * 0.14)
                    .fill(background)
                    .overlay {
                        if !item.backgroundImage.isEmpty {
                            DeckRemoteImage(link: item.backgroundImage, base: connection.endpoint?.httpBase, fill: true)
                                .clipShape(RoundedRectangle(cornerRadius: min(size.width, size.height) * 0.14))
                        }
                    }
                    .overlay {
                        if let flash { RoundedRectangle(cornerRadius: min(size.width, size.height) * 0.14).fill(flash.opacity(0.55)) }
                    }
                VStack(spacing: 4) {
                    if showIcon && !item.iconUrl.isEmpty {
                        DeckRemoteImage(link: item.iconUrl, base: connection.endpoint?.httpBase)
                            .frame(width: min(size.width, size.height) * 0.38, height: min(size.width, size.height) * 0.38)
                    } else if showIcon && !item.icon.isEmpty {
                        DeckIconView(name: item.icon, color: Color(cuebot: item.iconColor, fallback: titleColor),
                                     size: min(size.width, size.height) * (item.title.isEmpty ? 0.5 : 0.34))
                    }
                    if !item.title.isEmpty {
                        Text(item.title)
                            .font(.system(size: font, weight: .semibold))
                            .foregroundStyle(titleColor)
                            .multilineTextAlignment(.center)
                            .lineLimit(3)
                            .minimumScaleFactor(10 / font)
                            .padding(.horizontal, 2)
                            .background(backing, in: RoundedRectangle(cornerRadius: 6))
                            .accessibilityLabel(item.title)
                    }
                }
                .padding(6)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                if !item.value.isEmpty {
                    Text(item.value)
                        .font(.system(size: max(9, min(size.width, size.height) * 0.12), weight: .bold).monospacedDigit())
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(.black.opacity(0.45), in: Capsule())
                        .foregroundStyle(.white)
                        .padding(5)
                }
            }
            .frame(width: size.width, height: size.height)
            .scaleEffect(pressed && !reduceMotion ? 0.92 : 1)
        }
        .buttonStyle(PressRecorder(pressed: $pressed))
        .sensoryFeedback(trigger: feedbackTrigger) { _, _ in feedback }
        .accessibilityLabel(item.accessibilityName)
        .accessibilityValue(item.value)
        .accessibilityIdentifier("deck-button-\(item.id)")
    }
}

/// Tracks the finger on a button for the pressed animation.
private struct PressRecorder: ButtonStyle {
    @Binding var pressed: Bool

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .onChange(of: configuration.isPressed) { _, isPressed in
                withAnimation(.spring(duration: 0.15)) { pressed = isPressed }
            }
    }
}

/// Stand-ins while an Iconify icon loads (or when it cannot be fetched or drawn): common Material Design names map
/// to SF Symbols; others show the title only.
enum DeckIcons {
    private static let map: [String: String] = [
        "microphone": "mic.fill", "microphone-off": "mic.slash.fill", "volume-high": "speaker.wave.3.fill",
        "volume-off": "speaker.slash.fill", "music": "music.note", "play": "play.fill", "pause": "pause.fill",
        "stop": "stop.fill", "skip-next": "forward.end.fill", "skip-previous": "backward.end.fill", "camera": "camera.fill",
        "video": "video.fill", "video-off": "video.slash.fill", "record": "record.circle", "record-rec": "record.circle",
        "broadcast": "dot.radiowaves.left.and.right", "access-point": "dot.radiowaves.left.and.right", "chat": "bubble.left.fill",
        "message": "message.fill", "heart": "heart.fill", "star": "star.fill", "bell": "bell.fill", "timer": "timer",
        "timer-outline": "timer", "clock": "clock.fill", "lightbulb": "lightbulb.fill", "lightbulb-on": "lightbulb.max.fill",
        "gamepad-variant": "gamecontroller.fill", "controller": "gamecontroller.fill", "monitor": "display", "eye": "eye.fill",
        "eye-off": "eye.slash.fill", "account": "person.fill", "account-group": "person.3.fill", "gift": "gift.fill",
        "cash": "dollarsign.circle.fill", "currency-usd": "dollarsign.circle.fill", "trophy": "trophy.fill", "fire": "flame.fill",
        "lightning-bolt": "bolt.fill", "flash": "bolt.fill", "home": "house.fill", "cog": "gearshape.fill", "check": "checkmark",
        "close": "xmark", "plus": "plus", "minus": "minus", "arrow-left": "arrow.left", "arrow-right": "arrow.right",
        "refresh": "arrow.clockwise", "twitch": "tv", "youtube": "play.rectangle.fill", "discord": "bubble.left.and.bubble.right.fill",
        "coffee": "cup.and.saucer.fill", "skull": "exclamationmark.triangle.fill", "emoticon-happy": "face.smiling",
    ]

    static func symbol(for icon: String) -> String? {
        guard !icon.isEmpty else { return nil }
        let name = icon.split(separator: ":").last.map(String.init) ?? icon
        return map[name] ?? map[name.replacingOccurrences(of: "-outline", with: "")]
    }
}
