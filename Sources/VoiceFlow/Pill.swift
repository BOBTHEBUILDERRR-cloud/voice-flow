import AppKit
import SwiftUI

struct PillView: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store
    @ObservedObject var a: Assistant
    @LocalState private var over = false
    @Environment(\.accessibilityReduceMotion) private var still

    private var tint: Color {
        switch c.mode {
        case .dictate: Color(red: 0.24, green: 0.82, blue: 0.76)
        case .edit: Theme.command
        case .ask: askTint
        }
    }

    var body: some View {
        VStack {
            Spacer(minLength: 0)
            content
                .animation(still ? nil : .spring(duration: 0.28), value: c.phase)
                .animation(still ? nil : .spring(duration: 0.28), value: c.isLocked)
                .animation(still ? nil : .spring(duration: 0.28), value: c.live.isEmpty)
                .animation(still ? nil : .spring(duration: 0.28), value: a.aloud)
        }
        .padding(.bottom, 10)
        .frame(width: PillWindow.size.width, height: PillWindow.size.height)
    }

    @ViewBuilder private var content: some View {
        switch c.phase {
        case .idle:
            if a.aloud { talking } else if store.settings.showIdlePill {
                Button { c.startHandsFree() } label: {
                    HStack(spacing: 6) {
                        if over {
                            Image(systemName: "mic.fill").font(.system(size: 11))
                            Text("Click, or hold \(store.settings.hotkey.label)").font(.system(size: 11, weight: .medium))
                        }
                    }
                    .foregroundStyle(.white)
                    .frame(width: over ? 178 : 40, height: over ? 28 : 8)
                    .modifier(Shell())
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain).onHover { h in withAnimation(still ? nil : .spring(duration: 0.22)) { over = h } }
                .accessibilityLabel("Start dictating")
            }
        case .listening: listening.onAppear { over = false }
        case .thinking:
            HStack(spacing: 9) {
                ProgressView().controlSize(.small).environment(\.colorScheme, .dark)
                Text(c.mode == .dictate ? "Tidying up" : "Working on it").font(.system(size: 12, weight: .medium)).foregroundStyle(.white)
            }.padding(.horizontal, 16).frame(height: 36).modifier(Shell())
        case .message(let m):
            Text(m).font(.system(size: 12, weight: .medium)).foregroundStyle(.white).multilineTextAlignment(.center)
                .padding(.horizontal, 16).padding(.vertical, 10).modifier(Shell())
        }
    }

    /// Shown while an answer to a spoken question is on its way or being read out.
    private var talking: some View {
        HStack(spacing: 10) {
            round("stop.fill", "Stop", .white.opacity(0.16), .white) { a.stop() }
            if a.speaking {
                Image(systemName: "waveform").font(.system(size: 15, weight: .semibold)).foregroundStyle(askTint)
                    .symbolEffect(.variableColor.iterative, options: .repeating, isActive: !still)
            } else { ProgressView().controlSize(.small).environment(\.colorScheme, .dark) }
            Text(a.speaking ? "Talking" : a.searching ? "Searching the web" : "Thinking").font(.system(size: 12, weight: .medium)).foregroundStyle(.white)
            round("text.bubble", "Show the chat", .white.opacity(0.16), .white) { c.showChat() }
        }.padding(.horizontal, 8).frame(height: 38).modifier(Shell()).onAppear { over = false }
    }

    private var askTint: Color { Color(red: 0.55, green: 0.76, blue: 1) }

    private var listening: some View {
        VStack(spacing: 6) {
            if store.settings.livePreview, !c.live.isEmpty {
                Text(c.live.suffix(160)).font(.system(size: 12.5)).foregroundStyle(.white.opacity(0.92))
                    .lineLimit(2).truncationMode(.head).multilineTextAlignment(.center)
                    .padding(.horizontal, 6).padding(.top, 10)
            }
            HStack(spacing: 11) {
                if c.isLocked { round("xmark", "Cancel", .white.opacity(0.16), .white) { c.cancelByClick() } }
                if c.mode != .dictate { Text(c.mode == .ask ? "Ask" : "Edit").font(.system(size: 11, weight: .semibold)).foregroundStyle(tint) }
                HStack(spacing: 2.5) {
                    ForEach(Array(c.levels.enumerated()), id: \.offset) { _, l in
                        Capsule().fill(tint).frame(width: 2.5, height: 3 + CGFloat(l) * 19)
                    }
                }.frame(height: 22).animation(still ? nil : .linear(duration: 0.08), value: c.levels)
                if c.isLocked { round("checkmark", "Finish", tint, .black) { c.finishByClick() } }
            }.frame(height: 38)
        }
        .padding(.horizontal, c.isLocked ? 8 : 16)
        .frame(maxWidth: 380).fixedSize(horizontal: c.live.isEmpty || !store.settings.livePreview, vertical: true)
        .modifier(Shell())
    }

    private func round(_ icon: String, _ label: String, _ fill: Color, _ ink: Color, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: icon).font(.system(size: 10, weight: .bold)).foregroundStyle(ink)
                .frame(width: 24, height: 24).background(fill, in: Circle())
        }.buttonStyle(.plain).help(label).accessibilityLabel(label)
    }
}

private struct Shell: ViewModifier {
    func body(content: Content) -> some View {
        content.background(Color(red: 0.06, green: 0.08, blue: 0.09).opacity(0.94), in: RoundedRectangle(cornerRadius: 19))
            .overlay(RoundedRectangle(cornerRadius: 19).strokeBorder(.white.opacity(0.16)))
    }
}

/// Lets the first click act even though the app isn't in front.
private final class FirstClickView<V: View>: NSHostingView<V> {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

/// Floats above every app without ever taking keyboard focus.
@MainActor
final class PillWindow {
    static let size = CGSize(width: 420, height: 130)
    private let panel: NSPanel
    private var timer: Timer?

    init(_ c: Controller) {
        panel = NSPanel(contentRect: CGRect(origin: .zero, size: Self.size), styleMask: [.borderless, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        panel.level = .statusBar
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.contentView = FirstClickView(rootView: PillView(c: c, store: c.store, a: c.assistant))
        place()
        panel.orderFrontRegardless()
        // Follow the pointer to whichever display is in use.
        timer = Timer.scheduledTimer(withTimeInterval: 0.7, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.place() }
        }
    }

    private func place() {
        let mouse = NSEvent.mouseLocation
        guard let s = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main else { return }
        let p = CGPoint(x: s.visibleFrame.midX - Self.size.width / 2, y: s.visibleFrame.minY)
        if panel.frame.origin != p { panel.setFrameOrigin(p) }
    }
}
