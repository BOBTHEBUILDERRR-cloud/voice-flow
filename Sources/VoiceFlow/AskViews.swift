import AppKit
import SwiftUI

struct TurnView: View {
    let turn: Assistant.Turn
    let waiting: Bool
    var searching = false

    private var formatted: AttributedString {
        (try? AttributedString(markdown: turn.answer, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace))) ?? AttributedString(turn.answer)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(turn.question).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink).textSelection(.enabled)
            if let c = turn.context {
                Label(c.replacingOccurrences(of: "\n", with: " "), systemImage: "text.quote").font(.system(size: 11)).foregroundStyle(Theme.soft).lineLimit(1)
            }
            if turn.answer.isEmpty && waiting {
                HStack(spacing: 8) { ProgressView().controlSize(.small); Text(searching ? "Searching the web" : "Thinking").font(.system(size: 12)).foregroundStyle(Theme.soft) }
            } else {
                Text(formatted).font(.system(size: 13.5)).lineSpacing(3).foregroundStyle(turn.failed ? Theme.soft : Theme.ink)
                    .textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            }
            if let note = turn.note { Text(note).font(.system(size: 11)).foregroundStyle(Theme.soft) }
            if !turn.sources.isEmpty {
                VStack(alignment: .leading, spacing: 4) {
                    ForEach(turn.sources, id: \.self) { s in
                        Link(destination: s.url) { Label("\(s.title) (\(s.url.host() ?? ""))", systemImage: "link").lineLimit(1) }
                            .font(.system(size: 11)).help(s.url.absoluteString)
                    }
                }
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }
}

struct Conversation: View {
    @ObservedObject var a: Assistant
    var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    ForEach(a.turns) { TurnView(turn: $0, waiting: a.busy, searching: a.searching) }
                    Color.clear.frame(height: 1).id("end")
                }
            }
            .onChange(of: a.turns) { proxy.scrollTo("end", anchor: .bottom) }
        }
    }
}

struct AskField: View {
    @ObservedObject var a: Assistant
    let prompt: String
    @LocalState private var text = ""
    @FocusState private var focused: Bool
    var autofocus = false

    var body: some View {
        HStack(spacing: 8) {
            Field(prompt: prompt, text: $text, icon: "sparkles").focused($focused).onSubmit(send)
            if a.busy { Button("Stop") { a.stop() }.buttonStyle(FilledButton()) }
            else { Button("Ask", action: send).buttonStyle(FilledButton()).disabled(text.trimmingCharacters(in: .whitespaces).isEmpty) }
        }.onAppear { if autofocus { focused = true } }
    }

    private func send() {
        guard !a.busy, !text.trimmingCharacters(in: .whitespaces).isEmpty else { return }
        a.ask(text)
        text = ""
    }
}

struct AskPage: View {
    @ObservedObject var c: Controller
    @ObservedObject var a: Assistant
    @ObservedObject var store: Store
    @ObservedObject var claudeKey: APIKey
    @ObservedObject var groqKey: APIKey
    private var source: String {
        if c.cloud == nil { return "Answers come from the small AI on this Mac: private and free, but basic. Pick a smarter one in Settings." }
        return c.provider == .groq
            ? "Answers come from Groq's free plan. Your questions and any selected text are sent to Groq. It can't look things up, and it can be wrong."
            : "Answers come from Claude, which can search the web. Your questions and any selected text are sent to Anthropic. It can still be wrong."
    }
    private let ideas = ["Explain compound interest simply", "Give me 5 names for a study group", "What's a polite way to say no to a meeting?"]

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 5) {
                    Text("Ask").font(.system(size: 25, weight: .bold)).foregroundStyle(Theme.ink)
                    Text("In any app, hold \(c.store.settings.hotkey.label) and ⇧ Shift, then ask out loud. Select text first to ask about it.")
                        .font(.system(size: 13)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true)
                }
                Spacer()
                if !a.turns.isEmpty {
                    IconButton(icon: a.speaking ? "stop.fill" : "speaker.wave.2", help: a.speaking ? "Stop reading" : "Read the answer aloud") { a.toggleSpeaking() }
                    IconButton(icon: "square.and.pencil", help: "New conversation") { a.clear() }
                }
            }
            if a.turns.isEmpty {
                VStack(alignment: .leading, spacing: 8) {
                    ForEach(ideas, id: \.self) { idea in
                        Button { a.ask(idea) } label: {
                            HStack { Text(idea).font(.system(size: 13)).foregroundStyle(Theme.ink); Spacer(); Image(systemName: "arrow.up.right").foregroundStyle(Theme.soft) }
                                .card(13).contentShape(Rectangle())
                        }.buttonStyle(.plain)
                    }
                }
                Spacer()
            } else { Conversation(a: a) }
            AskField(a: a, prompt: "Ask anything", autofocus: true)
            Text(source)
                .font(.system(size: 11)).foregroundStyle(Theme.soft)
        }
        .frame(maxWidth: 720).padding(.horizontal, 34).padding(.top, 38).padding(.bottom, 20)
        .frame(maxWidth: .infinity, maxHeight: .infinity).background(Theme.back)
    }
}

/// The card that floats over other apps after asking by voice.
struct AnswerCard: View {
    @ObservedObject var c: Controller
    @ObservedObject var a: Assistant
    let close: () -> Void

    var body: some View {
        VStack(spacing: 12) {
            HStack(spacing: 2) {
                Logo().frame(width: 17, height: 13)
                Text("Ask").font(.system(size: 12, weight: .semibold)).foregroundStyle(Theme.soft).padding(.leading, 6)
                Spacer()
                IconButton(icon: a.speaking ? "stop.fill" : "speaker.wave.2", help: a.speaking ? "Stop reading" : "Read aloud") { a.toggleSpeaking() }
                IconButton(icon: "doc.on.doc", help: "Copy answer") { if let t = a.turns.last?.answer { c.copy(t) } }
                IconButton(icon: "text.insert", help: "Paste the answer where you were typing") {
                    guard !a.busy, let t = a.turns.last?.answer, !t.isEmpty else { return }
                    close()
                    c.pasteAnswer(t)
                }
                IconButton(icon: "xmark", help: "Close", action: close)
            }
            Conversation(a: a)
            AskField(a: a, prompt: "Ask a follow-up")
        }
        .padding(14).frame(width: AnswerWindow.size.width, height: AnswerWindow.size.height)
        .background(Theme.card, in: RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Theme.line))
        .tint(Theme.accent).onExitCommand(perform: close)
    }
}

/// Can take typing for follow-ups without bringing the whole app forward.
private final class KeyPanel: NSPanel {
    override var canBecomeKey: Bool { true }
}

@MainActor
final class AnswerWindow {
    static let size = CGSize(width: 440, height: 360)
    private let panel: NSPanel

    var isOpen: Bool { panel.isVisible }

    init(_ c: Controller) {
        panel = KeyPanel(contentRect: CGRect(origin: .zero, size: Self.size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = .floating
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.isMovableByWindowBackground = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.contentView = NSHostingView(rootView: AnswerCard(c: c, a: c.assistant) { [weak self, weak c] in
            c?.assistant.stop()
            c?.assistant.stopSpeaking()
            self?.panel.orderOut(nil)
        })
    }

    func show() {
        guard !panel.isVisible else { return }
        let mouse = NSEvent.mouseLocation
        guard let s = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main else { return }
        panel.setFrameOrigin(CGPoint(x: s.visibleFrame.midX - Self.size.width / 2, y: s.visibleFrame.minY + PillWindow.size.height))
        panel.orderFrontRegardless()
    }
}
