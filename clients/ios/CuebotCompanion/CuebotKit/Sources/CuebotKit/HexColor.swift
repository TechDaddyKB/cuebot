import Foundation

/// A color from Cuebot's CSS-style strings ("#fff", "#16161c", "#16161cff", "rgb(1,2,3)"), as 0...1 components.
public struct HexColor: Hashable, Sendable {
    public var red: Double, green: Double, blue: Double, alpha: Double

    public init(red: Double, green: Double, blue: Double, alpha: Double = 1) {
        (self.red, self.green, self.blue, self.alpha) = (red, green, blue, alpha)
    }

    /// True for colors where white text reads better than black (relative luminance below 0.4).
    public var isDark: Bool { luminance < 0.4 }

    public var luminance: Double {
        func linear(_ c: Double) -> Double { c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
        return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue)
    }

    public func contrast(with other: HexColor) -> Double {
        let a = luminance, b = other.luminance
        return (max(a, b) + 0.05) / (min(a, b) + 0.05)
    }

    public init?(_ text: String) {
        let s = text.trimmingCharacters(in: .whitespaces).lowercased()
        if s.hasPrefix("rgb") {
            let numbers = s.drop { $0 != "(" }.dropFirst().prefix { $0 != ")" }
                .split(separator: ",").compactMap { Double($0.trimmingCharacters(in: .whitespaces)) }
            guard numbers.count >= 3 else { return nil }
            self.init(red: numbers[0] / 255, green: numbers[1] / 255, blue: numbers[2] / 255,
                      alpha: numbers.count > 3 ? numbers[3] : 1)
            return
        }
        guard s.hasPrefix("#") else { return nil }
        var hex = String(s.dropFirst())
        if hex.count == 3 || hex.count == 4 { hex = hex.map { "\($0)\($0)" }.joined() }
        guard hex.count == 6 || hex.count == 8, let value = UInt64(hex, radix: 16) else { return nil }
        let hasAlpha = hex.count == 8
        let rgb = hasAlpha ? value >> 8 : value
        self.init(red: Double(rgb >> 16 & 0xff) / 255, green: Double(rgb >> 8 & 0xff) / 255, blue: Double(rgb & 0xff) / 255,
                  alpha: hasAlpha ? Double(value & 0xff) / 255 : 1)
    }
}

extension HexColor {
    /// Source-over blending onto an opaque sRGB surface.
    public func over(_ background: HexColor) -> HexColor {
        let a = min(1, max(0, alpha))
        return HexColor(red: red * a + background.red * (1 - a),
                        green: green * a + background.green * (1 - a),
                        blue: blue * a + background.blue * (1 - a))
    }

    /// A picture can contain any pixel. Test against the least favourable background.
    /// Translucent ink can make 4.5 impossible, even with a fully opaque patch.
    public func titlePatch(on fill: HexColor, picture: Bool) -> HexColor? {
        let black = HexColor(red: 0, green: 0, blue: 0)
        let white = HexColor(red: 1, green: 1, blue: 1)
        func ratio(_ bg: HexColor) -> Double { over(bg).contrast(with: bg) }
        if !picture && ratio(fill) >= 3 { return nil }
        let dark = ratio(black) >= ratio(white)
        let base = picture ? (dark ? white : black) : fill
        var patch = dark ? black : white
        var low = picture ? 0.55 : 0.35
        var high = 1.0
        patch.alpha = low
        if ratio(patch.over(base)) >= 4.5 { return patch }
        for _ in 0..<16 {
            patch.alpha = (low + high) / 2
            if ratio(patch.over(base)) >= 4.5 { high = patch.alpha } else { low = patch.alpha }
        }
        patch.alpha = high
        return patch
    }
}
