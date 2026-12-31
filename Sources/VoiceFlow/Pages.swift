import SwiftUI

struct DictionaryPage: View {
    @ObservedObject var store: Store
    @LocalState private var term = ""
    @LocalState private var heard = ""

    var body: some View {
        Page(title: "Dictionary", subtitle: "Names, jargon and brands it should always spell your way.") {
            VStack(alignment: .leading, spacing: 10) {
                HStack(spacing: 10) {
                    Field(prompt: "Word or name, like Aoife", text: $term)
                    Field(prompt: "Often misheard as (optional): Eva, Ifa", text: $heard)
                    Button("Add", action: add).buttonStyle(FilledButton()).disabled(term.trimmingCharacters(in: .whitespaces).isEmpty)
                }.onSubmit(add)
            }.card()
            if store.dictionary.isEmpty {
                Empty(icon: "character.book.closed", title: "No words yet", text: "Add the ones it keeps getting wrong. List what it hears instead and it'll swap in the right spelling.")
            } else {
                VStack(spacing: 0) {
                    ForEach(store.dictionary) { e in
                        if e.id != store.dictionary[0].id { Rectangle().fill(Theme.line).frame(height: 1) }
                        HStack {
                            Text(e.term).font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink)
                            if !e.heardAs.isEmpty {
                                Text("instead of " + e.heardAs.joined(separator: ", ")).font(.system(size: 12)).foregroundStyle(Theme.soft)
                            }
                            Spacer()
                            IconButton(icon: "pencil", help: "Edit") {
                                term = e.term; heard = e.heardAs.joined(separator: ", ")
                            }
                            IconButton(icon: "trash", help: "Delete") { store.dictionary.removeAll { $0.id == e.id } }
                        }.padding(.horizontal, 14).padding(.vertical, 8)
                    }
                }.card(0)
            }
        }
    }

    private func add() {
        let t = term.trimmingCharacters(in: .whitespaces)
        guard !t.isEmpty else { return }
        let list = heard.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        store.dictionary.removeAll { $0.term.caseInsensitiveCompare(t) == .orderedSame }
        store.dictionary.insert(DictionaryEntry(term: t, heardAs: list), at: 0)
        term = ""; heard = ""
    }
}

struct SnippetsPage: View {
    @ObservedObject var store: Store
    @LocalState private var trigger = ""
    @LocalState private var expansion = ""

    private var ready: Bool {
        !trigger.trimmingCharacters(in: .whitespaces).isEmpty && !expansion.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    var body: some View {
        Page(title: "Snippets", subtitle: "Say a short phrase and it types the long version.") {
            VStack(alignment: .leading, spacing: 10) {
                Field(prompt: "When I say, like “my scheduling link”", text: $trigger)
                TextField("Type this instead", text: $expansion, axis: .vertical).textFieldStyle(.plain).font(.system(size: 13)).lineLimit(3...8)
                    .padding(10).background(Theme.back, in: RoundedRectangle(cornerRadius: 8))
                    .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line))
                HStack { Spacer(); Button("Save snippet", action: add).buttonStyle(FilledButton()).disabled(!ready) }
            }.card()
            if store.snippets.isEmpty {
                Empty(icon: "text.badge.plus", title: "No snippets yet", text: "Good ones to start with: your email address, a meeting link, or a reply you send all the time.")
            } else {
                VStack(spacing: 0) {
                    ForEach(store.snippets) { s in
                        if s.id != store.snippets[0].id { Rectangle().fill(Theme.line).frame(height: 1) }
                        HStack(alignment: .top) {
                            VStack(alignment: .leading, spacing: 3) {
                                Text("“\(s.trigger)”").font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink)
                                Text(s.expansion).font(.system(size: 12)).foregroundStyle(Theme.soft).lineLimit(3)
                            }
                            Spacer()
                            IconButton(icon: "pencil", help: "Edit") { trigger = s.trigger; expansion = s.expansion }
                            IconButton(icon: "trash", help: "Delete") { store.snippets.removeAll { $0.id == s.id } }
                        }.padding(.horizontal, 14).padding(.vertical, 10)
                    }
                }.card(0)
            }
        }
    }

    private func add() {
        guard ready else { return }
        let t = trigger.trimmingCharacters(in: .whitespaces)
        store.snippets.removeAll { $0.trigger.caseInsensitiveCompare(t) == .orderedSame }
        store.snippets.insert(Snippet(trigger: t, expansion: expansion), at: 0)
        trigger = ""; expansion = ""
    }
}

struct StylePage: View {
    @ObservedObject var store: Store
    private let sample = "Hey, are you free for lunch tomorrow? Let's try the new place."
    private let short = "Sounds good, see you there."

    var body: some View {
        Page(title: "Style", subtitle: "It notices which app you're in and matches how you write there.") {
            ForEach(AppCategory.allCases) { cat in
                VStack(alignment: .leading, spacing: 12) {
                    HStack(spacing: 10) {
                        Image(systemName: cat.icon).foregroundStyle(Theme.accent).frame(width: 22)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(cat.label).font(.system(size: 14, weight: .semibold)).foregroundStyle(Theme.ink)
                            Text(cat.examples).font(.system(size: 12)).foregroundStyle(Theme.soft)
                        }
                        Spacer()
                        Picker("Style for \(cat.label)", selection: Binding(
                            get: { store.settings.tone(for: cat) },
                            set: { store.settings.tones[cat.rawValue] = $0 }
                        )) { ForEach(Tone.allCases) { Text($0.label).tag($0) } }
                        .pickerStyle(.segmented).labelsHidden().frame(width: 270)
                    }
                    let tone = store.settings.tone(for: cat)
                    VStack(alignment: .leading, spacing: 6) {
                        Text(TextRules.apply(tone: tone, to: sample))
                        Text(TextRules.apply(tone: tone, to: short))
                    }
                    .font(.system(size: 13)).foregroundStyle(Theme.ink).padding(12).frame(maxWidth: .infinity, alignment: .leading)
                    .background(Theme.back, in: RoundedRectangle(cornerRadius: 8))
                    Text(tone.detail).font(.system(size: 12)).foregroundStyle(Theme.soft)
                }.card()
            }
        }
    }
}

struct NotesPage: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store
    @LocalState private var selected: UUID?
    @FocusState private var editing: Bool

    private var sorted: [Note] { store.notes.sorted { $0.modified > $1.modified } }
    private var index: Int? { store.notes.firstIndex { $0.id == selected } }

    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                HStack {
                    Text("Notes").font(.system(size: 18, weight: .bold)).foregroundStyle(Theme.ink)
                    Spacer()
                    IconButton(icon: "square.and.pencil", help: "New note", action: add)
                }.padding(.leading, 8).padding(.bottom, 6)
                ScrollView {
                    VStack(spacing: 3) {
                        ForEach(sorted) { n in
                            Button { selected = n.id } label: {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(n.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink).lineLimit(1)
                                    Text(n.modified.formatted(date: .abbreviated, time: .shortened)).font(.system(size: 11)).foregroundStyle(Theme.soft)
                                }
                                .padding(9).frame(maxWidth: .infinity, alignment: .leading)
                                .background(selected == n.id ? Theme.card : .clear, in: RoundedRectangle(cornerRadius: 8)).contentShape(Rectangle())
                            }.buttonStyle(.plain)
                        }
                    }
                }
            }.padding(.horizontal, 10).padding(.top, 38).frame(width: 200)
            Rectangle().fill(Theme.line).frame(width: 1)
            if let i = index {
                VStack(spacing: 0) {
                    HStack(spacing: 2) {
                        Spacer()
                        IconButton(icon: "doc.on.doc", help: "Copy note") { c.copy(store.notes[i].text) }
                        IconButton(icon: "trash", help: "Delete note") {
                            let id = selected
                            selected = sorted.first { $0.id != id }?.id
                            store.notes.removeAll { $0.id == id }
                        }
                    }.padding(.horizontal, 14).padding(.top, 34)
                    TextEditor(text: Binding(
                        get: { index.map { store.notes[$0].text } ?? "" },
                        set: { v in if let i = index, store.notes[i].text != v { store.notes[i].text = v; store.notes[i].modified = Date() } }
                    ))
                    .font(.system(size: 14)).lineSpacing(4).foregroundStyle(Theme.ink).scrollContentBackground(.hidden)
                    .focused($editing).padding(.horizontal, 24).padding(.bottom, 20).id(selected)
                }
            } else {
                VStack(spacing: 14) {
                    Empty(icon: "note.text", title: "Think out loud", text: "Open a note, hold \(store.settings.hotkey.label) and talk. Notes stay on this Mac.")
                    Button("New note", action: add).buttonStyle(FilledButton())
                }.padding(34).frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .background(Theme.back).onAppear { if selected == nil { selected = sorted.first?.id } }
    }

    private func add() {
        let n = Note()
        store.notes.insert(n, at: 0)
        selected = n.id
        Task { try? await Task.sleep(for: .milliseconds(80)); editing = true }
    }
}

struct SettingsPage: View {
    @ObservedObject var c: Controller
    @ObservedObject var store: Store
    @ObservedObject var natural: NaturalVoice
    @ObservedObject var claudeKey: APIKey
    @ObservedObject var groqKey: APIKey
    @LocalState private var locales: [(id: String, name: String)] = []
    @LocalState private var mics: [(uid: String, name: String)] = []
    @LocalState private var confirmClear = false

    var body: some View {
        Page(title: "Settings", subtitle: c.cloud == nil ? "Everything runs and stays on this Mac." : "Dictation stays on this Mac. Ask and Edit use \(c.provider == .groq ? "Groq" : "Claude").") {
            group("Dictation") {
                row("Dictation key", "Hold it to talk") {
                    menu($store.settings.hotkey) { ForEach(HotkeyChoice.allCases) { Text($0.label).tag($0) } }
                }
                row("Language", languageNote) {
                    menu($store.settings.localeID) {
                        Text("Same as this Mac").tag("")
                        ForEach(locales, id: \.id) { Text($0.name).tag($0.id) }
                    }
                }
                row("Microphone", nil) {
                    menu($store.settings.microphoneUID) {
                        Text("System default").tag("")
                        ForEach(mics, id: \.uid) { Text($0.name).tag($0.uid) }
                    }
                }
                row("AI cleanup", Cleaner.unavailableReason ?? "Fixes punctuation, false starts and self-corrections, and writes lists") { toggle($store.settings.aiCleanup) }
            }
            group("Ask and Edit") {
                row("AI", nil) {
                    menu(Binding(get: { c.provider }, set: { store.settings.provider = $0 })) { ForEach(AIProvider.allCases) { Text($0.label).tag($0) } }
                }
                switch c.provider {
                case .onDevice:
                    Text("Runs on this Mac with no limits, but it's basic. Groq is free and much smarter.").font(.system(size: 12))
                        .foregroundStyle(Theme.soft).frame(maxWidth: .infinity, alignment: .leading)
                case .groq:
                    KeyEntry(key: groqKey, about: "Make a free Groq account, create a key and paste it here. Your questions, instructions and selected text are sent to Groq. The free plan has a daily limit; when it runs out, the built-in AI takes over. Dictation stays on this Mac.",
                             link: "Get a free key at console.groq.com", url: "https://console.groq.com/keys") { GroqClient(key: $0) }
                case .claude:
                    KeyEntry(key: claudeKey, about: "Anthropic charges your API account for what you use. Your questions, instructions and selected text are sent to Anthropic. Dictation stays free and on this Mac.",
                             link: "Get a key at platform.claude.com", url: "https://platform.claude.com/settings/keys") { ClaudeClient(key: $0, model: store.settings.claudeModel) }
                    if claudeKey.value != nil {
                        row("Model", "Smarter models cost more per question") {
                            menu($store.settings.claudeModel) { ForEach(ClaudeModel.allCases) { Text($0.label).tag($0) } }
                        }
                    }
                }
            }
            group("Voice answers") {
                row("Answer out loud", "When you ask by voice, it talks back. The conversation is saved in Ask") { toggle($store.settings.speakAnswers) }
                if store.settings.speakAnswers {
                    row("Voice", voiceNote) {
                        HStack(spacing: 8) {
                            Button("Play") { c.previewVoice() }
                            menu(voiceChoice) {
                                Text("Best available").tag("")
                                if c.locale.language.languageCode?.identifier == "en" {
                                    ForEach(NaturalVoice.voices, id: \.self) { Text("\($0.capitalized) (natural)").tag(NaturalVoice.id($0)) }
                                }
                                ForEach(Speaker.personalVoices(), id: \.identifier) { Text(Speaker.label($0)).tag($0.identifier) }
                                ForEach(Speaker.voices(for: c.locale), id: \.identifier) { Text(Speaker.label($0)).tag($0.identifier) }
                            }
                        }.fixedSize()
                    }
                    if Speaker.personalVoices().isEmpty {
                        row("Personal Voice", c.personalVoiceProblem ?? "Answer in the voice you made in System Settings") {
                            Button("Use my Personal Voice") { c.usePersonalVoice() }
                        }
                    }
                }
            }
            group("While dictating") {
                row("Live preview", "Show words as you say them") { toggle($store.settings.livePreview) }
                row("Sounds", nil) { toggle($store.settings.sounds) }
                row("Mute other audio", "Silences your speakers until you're done") { toggle($store.settings.muteWhileDictating) }
                row("Show the bar when idle", "A small bar at the bottom of the screen. Click it to start") { toggle($store.settings.showIdlePill) }
            }
            group("App") {
                UpdateRow(c: c, updater: c.updater)
                row("Update automatically", "Installs new versions while you're away from your Mac") { toggle($store.settings.autoUpdate) }
                row("Open at login", nil) { toggle(Binding(get: { c.launchesAtLogin }, set: { c.launchesAtLogin = $0 })) }
                row("Keep history", "Older dictations are deleted. Your stats stay") {
                    menu($store.settings.retention) { ForEach(Retention.allCases) { Text($0.label).tag($0) } }
                }
                row("Clear history", "\(store.history.count) saved") {
                    Button("Clear…") { confirmClear = true }.disabled(store.history.isEmpty)
                }
                row("Your data", "Plain files you can back up") {
                    Button("Show in Finder") { store.flush(); NSWorkspace.shared.open(store.folder) }
                }
            }
        }
        .task {
            mics = AudioDevices.microphones
            locales = await Self.localeList()
        }
        .onChange(of: store.settings.hotkey) { _, k in c.hotkeys.setChoice(k) }
        .onChange(of: store.settings.localeID) { c.prepareEngine() }
        .onChange(of: store.settings.voiceID) { c.prepareNaturalVoice() }
        .onChange(of: store.settings.speakAnswers) { c.prepareNaturalVoice() }
        .onChange(of: store.settings.retention) { store.pruneHistory() }
        .confirmationDialog("Delete all saved dictations?", isPresented: $confirmClear) {
            Button("Delete all", role: .destructive) { store.history = [] }
        } message: { Text("This can't be undone.") }
    }

    /// Shows "Best available" when the saved voice isn't installed any more.
    private var voiceChoice: Binding<String> {
        Binding(get: {
            let id = store.settings.voiceID
            if id.hasPrefix(NaturalVoice.prefix), c.wantsNaturalVoice { return id }
            return (Speaker.personalVoices() + Speaker.voices(for: c.locale)).contains { $0.identifier == id } ? id : ""
        }, set: { store.settings.voiceID = $0 })
    }

    private var voiceNote: String {
        guard c.wantsNaturalVoice else { return "Pick a natural voice for one that sounds like a person" }
        return switch natural.state {
        case .off, .loading: "Getting the natural voice ready"
        case .downloading(let done): "Downloading the natural voice, \(Int(done * 100))%. Using Apple's until then"
        case .ready: "Runs on this Mac. Nothing is sent anywhere"
        case .failed(let why): "Couldn't get the natural voice, so Apple's is used. \(why)"
        }
    }

    private var languageNote: String {
        switch c.engine {
        case .loading: "Getting this language ready"
        case .ready: "Ready"
        case .failed(let why): why
        }
    }

    private static func localeList() async -> [(id: String, name: String)] {
        await LiveTranscriber.supported().map { ($0.identifier, Locale.current.localizedString(forIdentifier: $0.identifier) ?? $0.identifier) }
            .sorted { $0.1 < $1.1 }
    }

    private func group<V: View>(_ title: String, @ViewBuilder _ rows: () -> V) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title).font(.system(size: 12, weight: .semibold)).foregroundStyle(Theme.soft)
            VStack(spacing: 15) { rows() }.card()
        }
    }

    private func row<V: View>(_ title: String, _ note: String?, @ViewBuilder _ control: () -> V) -> some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink)
                if let note { Text(note).font(.system(size: 12)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: 20)
            control().accessibilityLabel(title)
        }
    }

    private func toggle(_ b: Binding<Bool>) -> some View {
        Toggle("", isOn: b).toggleStyle(.switch).labelsHidden().controlSize(.small)
    }

    private func menu<T: Hashable, V: View>(_ b: Binding<T>, @ViewBuilder _ items: () -> V) -> some View {
        Picker("", selection: b, content: items).labelsHidden().fixedSize().frame(maxWidth: 260, alignment: .trailing)
    }
}

/// Asks for an API key, proves it works, then keeps it in the Keychain.
struct KeyEntry: View {
    @ObservedObject var key: APIKey
    let about: String, link: String, url: String
    let client: (String) -> any CloudAI
    @LocalState private var draft = ""
    @LocalState private var checking = false
    @LocalState private var problem: String?

    private var typed: String { draft.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        if key.value != nil {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text("API key").font(.system(size: 13, weight: .medium)).foregroundStyle(Theme.ink)
                    Text("Saved in your Keychain").font(.system(size: 12)).foregroundStyle(Theme.soft)
                }
                Spacer()
                Button("Remove") { key.remove() }
            }
        } else {
            VStack(alignment: .leading, spacing: 10) {
                Text(about).font(.system(size: 12)).foregroundStyle(Theme.soft).fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 8) {
                    SecureField("Paste your API key", text: $draft).textFieldStyle(.roundedBorder).onSubmit(save)
                    if checking { ProgressView().controlSize(.small) }
                    Button("Save", action: save).buttonStyle(FilledButton()).disabled(checking || typed.isEmpty)
                }
                if let problem { Text(problem).font(.system(size: 12)).foregroundStyle(Theme.warn) }
                Link(link, destination: URL(string: url)!).font(.system(size: 12))
            }.frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func save() {
        let k = typed
        guard !k.isEmpty, !checking else { return }
        checking = true
        problem = nil
        Task {
            do {
                try await client(k).verify()
                try key.save(k)
                draft = ""
            } catch { problem = (error as? CloudUnavailable).map { $0.reason + ". Try again." } ?? error.localizedDescription }
            checking = false
        }
    }
}
