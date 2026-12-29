import SwiftUI

// In this SDK `@State` is a macro whose plugin ships only with full Xcode.
// The property wrapper is still there, and the alias reaches it.
typealias LocalState = SwiftUI.State

enum Theme {
    static func adaptive(_ light: UInt32, _ dark: UInt32) -> Color {
        func ns(_ h: UInt32) -> NSColor {
            NSColor(srgbRed: CGFloat(h >> 16 & 255) / 255, green: CGFloat(h >> 8 & 255) / 255, blue: CGFloat(h & 255) / 255, alpha: 1)
        }
        return Color(nsColor: NSColor(name: nil) { $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? ns(dark) : ns(light) })
    }
    static let back = adaptive(0xF4F6F7, 0x14181B)
    static let side = adaptive(0xE9EDEF, 0x0F1315)
    static let card = adaptive(0xFFFFFF, 0x1D2327)
    static let line = adaptive(0xDCE2E5, 0x2C3439)
    static let ink = adaptive(0x172126, 0xEDF2F4)
    static let soft = adaptive(0x5B6970, 0x9BA9B0)
    static let accent = adaptive(0x0B7A75, 0x3CC9BC)
    static let command = Color(red: 1, green: 0.71, blue: 0.33)
    static let warn = adaptive(0xB4530A, 0xF5A55B)
}

struct Card: ViewModifier {
    var padding: CGFloat = 16
    func body(content: Content) -> some View {
        content.padding(padding)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Theme.line))
    }
}
extension View { func card(_ p: CGFloat = 16) -> some View { modifier(Card(padding: p)) } }

struct FilledButton: ButtonStyle {
    @Environment(\.isEnabled) private var enabled
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(.system(size: 13, weight: .semibold))
            .foregroundStyle(Theme.adaptive(0xFFFFFF, 0x08201E))
            .padding(.horizontal, 14).padding(.vertical, 7)
            .background(Theme.accent.opacity(configuration.isPressed ? 0.8 : 1), in: RoundedRectangle(cornerRadius: 8))
            .opacity(enabled ? 1 : 0.4)
    }
}

struct IconButton: View {
    let icon: String, help: String
    let action: () -> Void
    @LocalState private var over = false
    var body: some View {
        Button(action: action) {
            Image(systemName: icon).font(.system(size: 12, weight: .medium)).frame(width: 26, height: 26)
                .foregroundStyle(over ? Theme.ink : Theme.soft)
                .background(over ? Theme.line : .clear, in: RoundedRectangle(cornerRadius: 7))
                .contentShape(Rectangle())
        }.buttonStyle(.plain).onHover { over = $0 }.help(help).accessibilityLabel(help)
    }
}

struct Field: View {
    let prompt: String
    @Binding var text: String
    var icon: String?
    var body: some View {
        HStack(spacing: 7) {
            if let icon { Image(systemName: icon).foregroundStyle(Theme.soft).font(.system(size: 12)) }
            TextField(prompt, text: $text).textFieldStyle(.plain).font(.system(size: 13))
        }
        .padding(.horizontal, 10).padding(.vertical, 8)
        .background(Theme.back, in: RoundedRectangle(cornerRadius: 8))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line))
    }
}

struct Page<Content: View>: View {
    let title: String, subtitle: String
    @ViewBuilder let content: Content
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                VStack(alignment: .leading, spacing: 5) {
                    Text(title).font(.system(size: 25, weight: .bold)).foregroundStyle(Theme.ink)
                    Text(subtitle).font(.system(size: 13)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true)
                }
                content
            }
            .frame(maxWidth: 720, alignment: .leading).padding(.horizontal, 34).padding(.top, 38).padding(.bottom, 34)
            .frame(maxWidth: .infinity)
        }.background(Theme.back)
    }
}

struct Empty: View {
    let icon: String, title: String, text: String
    var body: some View {
        VStack(spacing: 7) {
            Image(systemName: icon).font(.system(size: 24)).foregroundStyle(Theme.accent).padding(.bottom, 4)
            Text(title).font(.system(size: 14, weight: .semibold)).foregroundStyle(Theme.ink)
            Text(text).font(.system(size: 13)).foregroundStyle(Theme.soft).multilineTextAlignment(.center).frame(maxWidth: 380)
        }.frame(maxWidth: .infinity).padding(.vertical, 34).card()
    }
}
