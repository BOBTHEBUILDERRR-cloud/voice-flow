import AppKit
import AVFoundation
import Combine
import ServiceManagement
import SwiftUI

/// Runs a dictation from key press to pasted text.
@MainActor
final class Controller: ObservableObject {
    enum Phase: Equatable { case idle, listening, thinking, message(String) }
    enum Engine: Equatable { case loading, ready, failed(String) }

    @Published var phase = Phase.idle
    @Published var section = Section.home
    @Published var personalVoiceProblem: String?
    var openWindow: () -> Void = {}
    @Published var isLocked = false
    @Published var mode = Mode.dictate
    @Published var live = ""
    @Published var levels: [Float] = Array(repeating: 0, count: Controller.bars)
    @Published var engine = Engine.loading
    @Published var micAllowed = false
    @Published var accessibilityAllowed = false

    static let bars = 24
    let store: Store
    let assistant = Assistant()
    let claudeKey: APIKey
    let groqKey: APIKey
    let updater = Updater()
    private lazy var answers = AnswerWindow(self)
    private(set) var hotkeys: HotkeyListener!
    private let recorder = Recorder()
    private var transcriber: LiveTranscriber?
    private var format: AVAudioFormat?
    private(set) var locale = Locale(identifier: "en_US")
    private var began = Date()
    private var generation = 0          // lets late callbacks from an old dictation be ignored
    private var startup: Task<Void, Error>?
    private var limit: Task<Void, Never>?
    private var mutedDevice: AudioDeviceID?
    private var watcher: AnyCancellable?
    private var prepareTask: Task<Void, Never>?

    init(store: Store, keychain: Bool = true) {
        self.store = store
        claudeKey = APIKey("Claude API key", persistent: keychain)
        groqKey = APIKey("Groq API key", persistent: keychain)
        assistant.speaker.voice = { [weak self] in self.flatMap { Speaker.pick($0.store.settings.voiceID, for: $0.locale) } }
        assistant.speaker.naturalVoice = { [weak self] in
            guard let self, self.wantsNaturalVoice, self.assistant.speaker.natural.state == .ready else { return nil }
            let name = String(self.store.settings.voiceID.dropFirst(NaturalVoice.prefix.count))
            return NaturalVoice.voices.contains(name) ? name : NaturalVoice.voices[0]
        }
        watcher = assistant.$aloud.combineLatest(assistant.$speaking).sink { [weak self] in self?.hotkeys?.setTalking($0 || $1) }
        assistant.cloud = { [weak self] in self?.cloud }
        hotkeys = HotkeyListener { [weak self] in self?.perform($0) }
    }

    func installUpdate(quietly: Bool = false) {
        guard phase != .listening, phase != .thinking else { return }     // never cut off a dictation
        store.flush()
        updater.installAndRestart(quietly: quietly, keys: [claudeKey, groqKey])
    }

    /// Set by the app: whether its window is open.
    var windowIsOpen: () -> Bool = { false }

    /// Installs a waiting update once nobody has touched the Mac for two minutes and Voice Flow isn't in use.
    private func updateIfIdle() {
        updater.check()
        let idle = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0)!)
        // An unsigned version would lose its permissions, so that update waits for a click.
        guard store.settings.autoUpdate, updater.hasUpdate, updater.canKeepPermissions, idle > 120,
              phase == .idle, !assistant.aloud, !assistant.speaking, !assistant.busy, !windowIsOpen(), !answers.isOpen else { return }
        installUpdate(quietly: true)
    }

    /// Someone who added a Claude key before there was a choice keeps using it.
    var provider: AIProvider { store.settings.provider ?? (claudeKey.value == nil ? .onDevice : .claude) }

    /// The online AI in use, or nil when it's the built-in one or has no key yet.
    var cloud: (any CloudAI)? {
        switch provider {
        case .onDevice: nil
        case .groq: groqKey.value.map { GroqClient(key: $0) }
        case .claude: claudeKey.value.map { ClaudeClient(key: $0, model: store.settings.claudeModel) }
        }
    }

    /// The natural voice is the default, but only speaks English.
    var wantsNaturalVoice: Bool {
        let id = store.settings.voiceID
        return store.settings.speakAnswers && locale.language.languageCode?.identifier == "en" && (id.isEmpty || id.hasPrefix(NaturalVoice.prefix))
    }

    func prepareNaturalVoice() {
        if wantsNaturalVoice { Task { await assistant.speaker.natural.prepare() } }
    }

    // MARK: Setup

    func launch() {
        hotkeys.setChoice(store.settings.hotkey)
        prepareEngine()
        refreshPermissions()
        Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshPermissions() }
        }
        if store.settings.usePersonalVoice { usePersonalVoice(select: false) }
        updater.forgetUnsignedVersions()
        updater.check()
        Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.updateIfIdle() }
        }
        Task { try? await Task.sleep(for: .seconds(10)); await updater.look() }
        Timer.scheduledTimer(withTimeInterval: 4 * 3600, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { _ = Task { await self?.updater.look() } }
        }
        Timer.scheduledTimer(withTimeInterval: 600, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.store.pruneHistory() }
        }
    }

    func refreshPermissions() {
        let mic = AVCaptureDevice.authorizationStatus(for: .audio) == .authorized
        if mic != micAllowed { micAllowed = mic }
        let ax = AXIsProcessTrusted()
        if ax != accessibilityAllowed { accessibilityAllowed = ax }
        if ax { hotkeys.start() }
    }

    func requestMic() {
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined {
            Task { _ = await AVCaptureDevice.requestAccess(for: .audio); refreshPermissions() }
        } else { openSettings("Privacy_Microphone") }
    }

    func requestAccessibility() {
        AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
        openSettings("Privacy_Accessibility")
    }

    func openSettings(_ pane: String) {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane)")!)
    }

    func prepareEngine() {
        prepareTask?.cancel()
        engine = .loading
        let id = store.settings.localeID
        prepareTask = Task {
            let loc = await LiveTranscriber.resolveLocale(id)
            do {
                let f = try await LiveTranscriber.prepare(loc)
                guard !Task.isCancelled else { return }
                locale = loc
                format = f
                engine = .ready
                prepareNaturalVoice()
                if store.settings.aiCleanup { Cleaner.prewarm() }
            } catch {
                if !Task.isCancelled { engine = .failed(error.localizedDescription) }
            }
        }
    }

    // MARK: Dictation

    private func perform(_ action: HotkeyMachine.Action) {
        switch action {
        case .start(let mode): start(mode)
        case .setMode(let m): if phase == .listening { mode = m }
        case .lock: isLocked = true
        case .finish: finish()
        case .cancel: cancel()
        case .hush: assistant.stop()
        case .waitForSecondTap: break
        }
    }

    /// Started by clicking instead of holding the key.
    func startHandsFree() {
        guard phase != .listening, phase != .thinking else { return }
        hotkeys.forceLock()
        start(.dictate)
        if phase == .listening { isLocked = true }
    }

    private func start(_ mode: Mode) {
        if phase == .listening { return }
        if phase == .thinking { hotkeys.reset(); return }
        guard micAllowed else { requestMic(); return fail("Voice Flow needs microphone access") }
        guard let format else {
            if case .failed(let why) = engine { return fail(why) }
            return fail("Still loading the speech model, try again in a moment")
        }
        assistant.stopSpeaking()              // talking over an answer interrupts it
        generation += 1
        let mine = generation
        began = Date()
        live = ""
        self.mode = mode
        isLocked = false
        levels = Array(repeating: 0, count: Self.bars)
        phase = .listening

        let words = store.dictionary.map(\.term)
        let t = LiveTranscriber(locale: locale, vocabulary: words) { [weak self] text in
            Task { @MainActor in if let self, self.generation == mine { self.live = text } }
        }
        transcriber = t
        let mic = store.settings.microphoneUID
        startup = Task { [recorder, weak self] in
            try await recorder.start(format: format, deviceUID: mic, onBuffer: { t.append($0) }, onLevel: { level in
                Task { @MainActor in
                    guard let self, self.generation == mine, self.phase == .listening else { return }
                    self.levels = Array(self.levels.dropFirst()) + [level]
                }
            })
        }
        Task {
            do { try await startup?.value } catch {
                if generation == mine { cancel(); fail(error.localizedDescription) }
                return
            }
            // A quick brush of the key stays silent.
            try? await Task.sleep(for: .milliseconds(200))
            guard generation == mine, phase == .listening else { return }
            play("Tink")
            if store.settings.muteWhileDictating {
                try? await Task.sleep(for: .milliseconds(150))
                if generation == mine, phase == .listening, mutedDevice == nil { mutedDevice = AudioDevices.muteOutput() }
            }
        }
        limit = Task {
            try? await Task.sleep(for: .seconds(20 * 60))
            if !Task.isCancelled, generation == mine, phase == .listening { hotkeys.reset(); finish() }
        }
    }

    func unmute() {
        if let id = mutedDevice { AudioDevices.setMute(id, false); mutedDevice = nil }
    }

    func cancelByClick() { hotkeys.reset(); cancel() }
    func finishByClick() { hotkeys.reset(); finish() }

    private func cancel() {
        guard phase == .listening else { return }
        generation += 1
        limit?.cancel()
        let t = transcriber, s = startup
        transcriber = nil
        phase = .idle
        unmute()
        Task {
            _ = try? await s?.value
            if phase != .listening { await recorder.stop() }
            t?.cancel()
        }
    }

    private func finish() {
        guard phase == .listening, let t = transcriber else { return }
        phase = .thinking
        limit?.cancel()
        transcriber = nil
        let mode = mode
        Task {
            _ = try? await startup?.value
            try? await Task.sleep(for: .milliseconds(120))      // catch the tail of the last word
            await recorder.stop()
            let seconds = Date().timeIntervalSince(began)
            unmute()
            play("Pop")
            do {
                let raw = try await t.finish()
                guard !raw.isEmpty else { return fail("Didn't catch that") }
                switch mode {
                case .dictate: await deliver(raw, seconds)
                case .edit: try await runCommand(raw, seconds)
                case .ask: ask(raw)
                }
                if phase == .thinking { phase = .idle }
            } catch {
                fail(mode == .edit ? (error as? FlowError)?.errorDescription ?? "That command didn't work" : "Couldn't transcribe that")
            }
        }
    }

    private func deliver(_ raw: String, _ seconds: Double) async {
        let target = Inserter.frontTarget()
        let text = await process(raw, category: target.category)
        guard !text.isEmpty else { return fail("Didn't catch that") }
        // Saved before pasting, so nothing is lost if there was no text field.
        store.record(HistoryEntry(raw: raw, text: text, app: target.name, seconds: seconds))
        await paste(text)
    }

    func process(_ raw: String, category: AppCategory) async -> String {
        let s = store.settings
        if let whole = TextRules.wholeSnippet(store.snippets, raw) { return whole }
        let english = locale.language.languageCode?.identifier == "en"
        var text = TextRules.tidy(raw, english: english)
        if s.aiCleanup {
            text = await Cleaner.clean(text, vocabulary: store.dictionary.map(\.term) + store.snippets.map(\.trigger), locale: locale)
        }
        text = TextRules.apply(tone: s.tone(for: category), to: text)
        text = TextRules.apply(dictionary: store.dictionary, to: text)
        return TextRules.apply(snippets: store.snippets, to: text)
    }

    private func runCommand(_ instruction: String, _ seconds: Double) async throws {
        let cloud = cloud
        if cloud == nil, let why = Cleaner.unavailableReason { return fail(why) }
        let target = Inserter.frontTarget()
        let selection = accessibilityAllowed ? await Inserter.selectedText() : nil
        let result: String
        if let cloud {
            do { result = try await cloud.command(instruction, selection: selection) } catch let e as CloudUnavailable {
                guard Cleaner.unavailableReason == nil else { throw FlowError(e.reason + ".") }
                result = try await Cleaner.command(instruction, selection: selection)
            }
        }
        else { result = try await Cleaner.command(instruction, selection: selection) }
        guard !result.isEmpty else { return fail("That command didn't work") }
        store.record(HistoryEntry(raw: instruction, text: result, app: target.name, seconds: seconds, isCommand: true))
        await paste(result, spaced: selection == nil)
    }

    private func ask(_ question: String) {
        if assistant.busy { assistant.stop() }
        assistant.ask(TextRules.apply(dictionary: store.dictionary, to: question),
                      context: accessibilityAllowed ? Inserter.visibleSelection() : nil,
                      aloud: store.settings.speakAnswers)
        if !store.settings.speakAnswers { answers.show() }
    }

    /// Asks macOS for the person's own recorded voice and switches to it.
    func usePersonalVoice(select: Bool = true) {
        Task {
            let status = await withCheckedContinuation { (c: CheckedContinuation<AVSpeechSynthesizer.PersonalVoiceAuthorizationStatus, Never>) in
                AVSpeechSynthesizer.requestPersonalVoiceAuthorization { c.resume(returning: $0) }
            }
            switch status {
            case .authorized:
                // The list can take a moment to include it after permission is given.
                for _ in 0..<10 where Speaker.personalVoices().isEmpty { try? await Task.sleep(for: .milliseconds(300)) }
                if let mine = Speaker.personalVoices().first {
                    personalVoiceProblem = nil
                    store.settings.usePersonalVoice = true
                    if select { store.settings.voiceID = mine.identifier; previewVoice() }
                } else {
                    personalVoiceProblem = "No finished Personal Voice on this Mac. If you made it on your iPhone, turn on sharing across devices there. New voices also take a while to finish."
                }
            case .unsupported: personalVoiceProblem = "This Mac doesn't support Personal Voice."
            default: personalVoiceProblem = "macOS is blocking it. In System Settings > Accessibility > Personal Voice, allow apps to request it and turn on Voice Flow."
            }
            objectWillChange.send()
        }
    }

    func previewVoice() {
        assistant.stopSpeaking()
        assistant.speaker.begin()
        assistant.speaker.end("Hi, this is how I'll sound when you ask me something.")
    }

    func showChat() {
        section = .ask
        openWindow()
    }

    func pasteAnswer(_ text: String) {
        Task {
            try? await Task.sleep(for: .milliseconds(150))
            await paste(text)
        }
    }

    private func paste(_ text: String, spaced: Bool = true) async {
        guard accessibilityAllowed else {
            copy(text)
            return fail("Copied. Allow Accessibility to paste automatically")
        }
        await Inserter.insert(text, spaced: spaced)
    }

    func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }

    func pasteLast() {
        guard let last = store.history.first else { return }
        Task {
            try? await Task.sleep(for: .milliseconds(200))       // let the menu close
            await paste(last.text)
        }
    }

    private func fail(_ message: String) {
        hotkeys.reset()
        phase = .message(message)
        Task {
            try? await Task.sleep(for: .seconds(4))
            if phase == .message(message) { phase = .idle }
        }
    }

    private func play(_ name: String) {
        guard store.settings.sounds, let s = NSSound(named: name) else { return }
        s.volume = 0.35
        s.play()
    }

    // MARK: Launch at login

    var launchesAtLogin: Bool {
        get { SMAppService.mainApp.status == .enabled }
        set {
            objectWillChange.send()
            do { try newValue ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister() }
            catch { store.saveError = "Couldn't change the login item: \(error.localizedDescription)" }
        }
    }

    /// macOS can also use fn for emoji or its own dictation, which gets in the way.
    static var fnKeyConflicts: Bool {
        (UserDefaults(suiteName: "com.apple.HIToolbox")?.object(forKey: "AppleFnUsageType") as? Int ?? 1) != 0
    }
}
