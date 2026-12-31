import SwiftUI

enum Section: String, CaseIterable, Identifiable {
    case home = "Home", ask = "Ask", dictionary = "Dictionary", snippets = "Snippets", style = "Style", notes = "Notes", settings = "Settings"
    var id: String { rawValue }
    var icon: String {
        switch self {
        case .home: "waveform"
        case .ask: "sparkles"
        case .dictionary: "character.book.closed"
        case .snippets: "text.badge.plus"
        case .style: "textformat"
        case .notes: "note.text"
        case .settings: "gearshape"
        }
    }
}

struct MainView: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store

    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 8) {
                    Logo().frame(width: 20, height: 16)
                    Text("Voice Flow").font(.system(size: 15, weight: .bold)).foregroundStyle(Theme.ink)
                }.padding(.leading, 10).padding(.top, 48).padding(.bottom, 16)
                ForEach(Section.allCases) { s in
                    if s == .settings { Spacer() }
                    Button { c.section = s } label: {
                        HStack(spacing: 9) {
                            Image(systemName: s.icon).frame(width: 18).foregroundStyle(c.section == s ? Theme.accent : Theme.soft)
                            Text(s.rawValue).foregroundStyle(c.section == s ? Theme.ink : Theme.soft)
                            Spacer()
                        }
                        .font(.system(size: 13, weight: c.section == s ? .semibold : .medium))
                        .padding(.horizontal, 10).frame(height: 33)
                        .background(c.section == s ? Theme.card : .clear, in: RoundedRectangle(cornerRadius: 8))
                        .contentShape(Rectangle())
                    }.buttonStyle(.plain).accessibilityAddTraits(c.section == s ? .isSelected : [])
                }
            }
            .padding(.horizontal, 12).padding(.bottom, 14).frame(width: 190).background(Theme.side)
            Rectangle().fill(Theme.line).frame(width: 1)
            VStack(spacing: 0) {
                if let e = store.saveError {
                    Text(e).font(.system(size: 12)).foregroundStyle(Theme.warn).padding(10).frame(maxWidth: .infinity).background(Theme.card)
                }
                switch c.section {
                case .home: HomePage(c: c, store: store)
                case .ask: AskPage(c: c, a: c.assistant, store: store, claudeKey: c.claudeKey, groqKey: c.groqKey)
                case .dictionary: DictionaryPage(store: store)
                case .snippets: SnippetsPage(store: store)
                case .style: StylePage(store: store)
                case .notes: NotesPage(c: c, store: store)
                case .settings: SettingsPage(c: c, store: store, natural: c.assistant.speaker.natural, claudeKey: c.claudeKey, groqKey: c.groqKey)
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .tint(Theme.accent).ignoresSafeArea().frame(minWidth: 780, minHeight: 540)
    }
}

/// Five bars that settle into a line: speech becoming text.
struct Logo: View {
    var color = Theme.accent
    var body: some View {
        GeometryReader { g in
            HStack(spacing: g.size.width * 0.09) {
                ForEach([0.45, 1, 0.7, 0.35, 0.16], id: \.self) { h in
                    Capsule().fill(color).frame(height: max(2, g.size.height * h))
                }
            }.frame(maxHeight: .infinity)
        }
    }
}

// MARK: Home

struct HomePage: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store
    @LocalState private var search = ""

    private var days: [(String, [HistoryEntry])] {
        let hits = search.isEmpty ? store.history : store.history.filter {
            $0.text.localizedCaseInsensitiveContains(search) || $0.app.localizedCaseInsensitiveContains(search)
        }
        return Dictionary(grouping: hits) { Store.dayKey($0.date) }.sorted { $0.key > $1.key }.map { ($0.key, $0.value) }
    }

    private func dayName(_ d: Date) -> String {
        if Calendar.current.isDateInToday(d) { return "Today" }
        if Calendar.current.isDateInYesterday(d) { return "Yesterday" }
        return d.formatted(.dateTime.weekday(.wide).month().day())
    }

    var body: some View {
        Page(title: "Talk. It types.", subtitle: "Hold \(store.settings.hotkey.label) in any app, speak, and let go.") {
            UpdateBanner(c: c, updater: c.updater)
            Setup(c: c, store: store)
            HStack(spacing: 0) {
                stat(store.totalWords.formatted(), "words dictated")
                stat("\(store.wordsPerMinute)", "words per minute")
                stat("\(store.streak())", "day streak")
                stat(store.minutesSaved >= 60 ? String(format: "%.1f h", Double(store.minutesSaved) / 60) : "\(store.minutesSaved) min", "saved vs. typing")
            }.card()
            VStack(alignment: .leading, spacing: 9) {
                shortcut([store.settings.hotkey.label], "Hold to talk, release to paste")
                shortcut([store.settings.hotkey.label, store.settings.hotkey.label], "Double-tap for hands-free, tap once to finish")
                shortcut([store.settings.hotkey.label, "⌃ Control"], "Hold both to edit selected text by voice")
                shortcut([store.settings.hotkey.label, "⇧ Shift"], "Hold both to ask the AI a question")
                shortcut(["esc"], "Cancel")
            }.frame(maxWidth: .infinity, alignment: .leading).card()
            if store.history.isEmpty {
                Empty(icon: "waveform", title: "Your dictations will show up here",
                      text: "Click into any text field, hold \(store.settings.hotkey.label) and say something.")
            } else {
                Field(prompt: "Search your dictations", text: $search, icon: "magnifyingglass")
                if days.isEmpty { Text("Nothing matches “\(search)”.").font(.system(size: 13)).foregroundStyle(Theme.soft) }
                LazyVStack(alignment: .leading, spacing: 18) {
                    ForEach(days, id: \.0) { _, entries in
                        VStack(alignment: .leading, spacing: 8) {
                            Text(dayName(entries[0].date)).font(.system(size: 12, weight: .semibold)).foregroundStyle(Theme.soft)
                            VStack(spacing: 0) {
                                ForEach(entries) { e in
                                    if e.id != entries[0].id { Rectangle().fill(Theme.line).frame(height: 1) }
                                    HistoryRow(entry: e, c: c, store: store)
                                }
                            }.card(0)
                        }
                    }
                }
            }
        }
    }

    private func stat(_ value: String, _ label: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(value).font(.system(size: 22, weight: .semibold)).monospacedDigit().foregroundStyle(Theme.ink)
            Text(label).font(.system(size: 12)).foregroundStyle(Theme.soft)
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func shortcut(_ keys: [String], _ what: String) -> some View {
        HStack(spacing: 12) {
            HStack(spacing: 4) {
                ForEach(Array(keys.enumerated()), id: \.offset) { _, k in
                    Text(k).font(.system(size: 11, weight: .semibold)).foregroundStyle(Theme.ink).padding(.horizontal, 7).padding(.vertical, 3)
                        .background(Theme.back, in: RoundedRectangle(cornerRadius: 5))
                        .overlay(RoundedRectangle(cornerRadius: 5).strokeBorder(Theme.line))
                }
            }.frame(width: 160, alignment: .leading)
            Text(what).font(.system(size: 13)).foregroundStyle(Theme.soft)
        }
    }
}

struct HistoryRow: View {
    let entry: HistoryEntry
    let c: Controller
    @ObservedObject var store: Store
    @LocalState private var over = false
    @LocalState private var showRaw = false
    @LocalState private var copied = false

    var body: some View {
        HStack(alignment: .top, spacing: 14) {
            Text(entry.date.formatted(date: .omitted, time: .shortened)).font(.system(size: 12)).monospacedDigit()
                .foregroundStyle(Theme.soft).frame(width: 62, alignment: .leading).padding(.top, 1)
            VStack(alignment: .leading, spacing: 5) {
                Text(entry.text).font(.system(size: 13)).foregroundStyle(Theme.ink).textSelection(.enabled).lineSpacing(2)
                if showRaw {
                    Text((entry.isCommand ? "You asked: " : "You said: ") + entry.raw).font(.system(size: 12)).foregroundStyle(Theme.soft).textSelection(.enabled)
                }
                Text(entry.isCommand ? "\(entry.app), voice edit" : entry.app).font(.system(size: 11)).foregroundStyle(Theme.soft)
            }.frame(maxWidth: .infinity, alignment: .leading)
            HStack(spacing: 0) {
                IconButton(icon: copied ? "checkmark" : "doc.on.doc", help: "Copy") {
                    c.copy(entry.text)
                    copied = true
                    Task { try? await Task.sleep(for: .seconds(1.2)); copied = false }
                }
                IconButton(icon: "quote.bubble", help: showRaw ? "Hide what you said" : "Show what you said") { showRaw.toggle() }
                IconButton(icon: "trash", help: "Delete") { store.history.removeAll { $0.id == entry.id } }
            }.opacity(over ? 1 : 0.35)
        }
        .padding(.horizontal, 14).padding(.vertical, 11).contentShape(Rectangle()).onHover { over = $0 }
    }
}

struct UpdateBanner: View {
    let c: Controller
    @ObservedObject var updater: Updater
    var body: some View {
        if updater.hasUpdate {
            HStack(spacing: 12) {
                Image(systemName: "arrow.down.circle.fill").font(.system(size: 17)).foregroundStyle(Theme.accent).frame(width: 24)
                VStack(alignment: .leading, spacing: 2) {
                    Text("A new version is ready").font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text(updater.canKeepPermissions ? "Voice Flow will close and reopen. It takes a few seconds." : "Voice Flow will close and reopen. Turn Accessibility on once more, and it stays on from then on.").font(.system(size: 12)).foregroundStyle(Theme.soft)
                }
                Spacer(minLength: 8)
                Button("Update") { c.installUpdate() }.buttonStyle(FilledButton())
            }.card()
        }
    }
}

struct UpdateRow: View {
    let c: Controller
    @ObservedObject var updater: Updater
    @LocalState private var checked = false
    @LocalState private var looking = false

    private func look() {
        looking = true
        Task { await updater.look(asked: true); looking = false; checked = true }
    }

    private var note: String {
        switch updater.state {
        case .upToDate: (checked ? "You have the latest version. " : "") + "Version \(updater.version). \(Updater.describe(updater.currentBuild))"
        case .downloading: "Downloading the new version"
        case .available(let b): "New version ready. \(Updater.describe(b))"
        case .installing: "Updating"
        case .failed(let why): why
        }
    }

    var body: some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) {
                Text("Updates").font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink)
                Text(note).font(.system(size: 12)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 20)
            switch updater.state {
            case .available: Button("Update and restart") { c.installUpdate() }.buttonStyle(FilledButton())
            case .installing, .downloading: ProgressView().controlSize(.small)
            case .failed:
                Button("Open website") { NSWorkspace.shared.open(URL(string: "https://bobthebuilderrr-cloud.github.io/voice-flow/")!) }
                Button("Try again") { look() }
            case .upToDate: Button(looking ? "Checking…" : "Check now") { look() }.disabled(looking)
            }
        }
    }
}

/// Shows only the steps that still need doing.
struct Setup: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store

    var body: some View {
        let fn = store.settings.hotkey == .fn && Controller.fnKeyConflicts
        let ai = store.settings.aiCleanup ? Cleaner.unavailableReason : nil
        if !c.micAllowed || !c.accessibilityAllowed || c.engine != .ready || fn || ai != nil {
            VStack(alignment: .leading, spacing: 14) {
                Text("Finish setting up").font(.system(size: 14, weight: .semibold)).foregroundStyle(Theme.ink)
                if !c.micAllowed {
                    step("mic", "Microphone", "So it can hear you. Audio is never saved or sent anywhere.", "Allow") { c.requestMic() }
                }
                if !c.accessibilityAllowed {
                    step("keyboard", "Accessibility", "So it can notice \(store.settings.hotkey.label) and paste into other apps. Turn on Voice Flow in the list.", "Open Settings") { c.requestAccessibility() }
                }
                switch c.engine {
                case .loading: step("arrow.down.circle", "Speech model", "Getting it ready. A new language may need a download.", nil) {}
                case .failed(let why): step("exclamationmark.triangle", "Speech model", why, "Try again") { c.prepareEngine() }
                case .ready: EmptyView()
                }
                if fn {
                    step("globe", "Free up the fn key", "In Keyboard settings, set “Press 🌐 key to” to “Do Nothing” so the emoji picker stays away.", "Open Settings") {
                        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.Keyboard-Settings.extension")!)
                    }
                }
                if let ai {
                    step("sparkles", "AI cleanup", ai + " Dictation still works without it.", "Open Settings") {
                        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.Siri-Settings.extension")!)
                    }
                }
            }.card()
        }
    }

    private func step(_ icon: String, _ title: String, _ text: String, _ button: String?, _ action: @escaping () -> Void) -> some View {
        HStack(spacing: 12) {
            Image(systemName: icon).font(.system(size: 15)).foregroundStyle(Theme.warn).frame(width: 24)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink)
                Text(text).font(.system(size: 12)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 8)
            if let button { Button(button, action: action).buttonStyle(FilledButton()).fixedSize() } else { ProgressView().controlSize(.small) }
        }
    }
}
