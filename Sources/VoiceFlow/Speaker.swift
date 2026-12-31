import AVFoundation

/// Reads an answer aloud while it's still being written, one finished sentence at a time.
@MainActor
final class Speaker: NSObject, AVSpeechSynthesizerDelegate {
    var voice: () -> AVSpeechSynthesisVoice? = { nil }
    var onChange: (Bool) -> Void = { _ in }
    let natural = NaturalVoice()
    /// The natural voice to use for the next answer, or nil for one of Apple's.
    var naturalVoice: () -> String? = { nil }
    /// Checks set this to collect sentences instead of making noise.
    var silentOutput: ((String) -> Void)?

    private let synth = AVSpeechSynthesizer()
    private var queued: Set<ObjectIdentifier> = []
    private var taken = ""            // the part of the answer already handed over
    private var ended = true
    private var usingNatural = false
    private(set) var isSpeaking = false { didSet { if isSpeaking != oldValue { onChange(isSpeaking) } } }

    override init() {
        super.init()
        synth.delegate = self
        natural.onDone = { [weak self] missed in
            guard let self else { return }
            self.usingNatural = false
            missed.forEach(self.sayWithApple)
            self.settle()
        }
    }

    func begin() {
        stop()
        ended = false
        startNatural()
    }

    private func startNatural() {
        guard silentOutput == nil, let voice = naturalVoice() else { return }
        usingNatural = true
        natural.begin(voice: voice)
    }

    /// Takes the whole answer so far.
    func feed(_ text: String) {
        guard !ended else { return }
        if !text.hasPrefix(taken) {       // the answer was restarted, for example after a web search
            silence()
            taken = ""
            startNatural()
        }
        let (sentences, used) = TextRules.finishedSentences(String(text.dropFirst(taken.count)), final: false)
        taken += used
        sentences.forEach(say)
    }

    func end(_ text: String) {
        guard !ended else { return }
        feed(text)
        let rest = TextRules.finishedSentences(String(text.dropFirst(taken.count)), final: true)
        rest.sentences.forEach(say)
        ended = true
        if usingNatural { natural.end() }
        settle()
    }

    func stop() {
        ended = true
        taken = ""
        silence()
        isSpeaking = false
    }

    private func silence() {
        queued = []
        usingNatural = false
        natural.stop()
        synth.stopSpeaking(at: .immediate)
    }

    private func say(_ sentence: String) {
        let words = TextRules.speakable(sentence)
        guard !words.isEmpty else { return }
        if let silentOutput { return silentOutput(words) }
        isSpeaking = true
        if usingNatural { natural.say(words) } else { sayWithApple(words) }
    }

    private func sayWithApple(_ words: String) {
        let u = AVSpeechUtterance(string: words)
        u.voice = voice()
        queued.insert(ObjectIdentifier(u))
        synth.speak(u)
    }

    private func settle() { if ended, queued.isEmpty, !usingNatural { isSpeaking = false; onChange(false) } }

    nonisolated func speechSynthesizer(_ s: AVSpeechSynthesizer, didFinish u: AVSpeechUtterance) {
        let id = ObjectIdentifier(u)
        Task { @MainActor in
            self.queued.remove(id)
            self.settle()
        }
    }

    // MARK: Voices

    /// Natural-sounding voices for a language, best first.
    static func voices(for locale: Locale) -> [AVSpeechSynthesisVoice] {
        let language = locale.language.languageCode?.identifier ?? "en"
        let exact = locale.identifier.replacingOccurrences(of: "_", with: "-")
        return AVSpeechSynthesisVoice.speechVoices()
            .filter { $0.language.hasPrefix(language) && $0.voiceTraits.isDisjoint(with: [.isNoveltyVoice, .isPersonalVoice]) && !$0.identifier.contains("eloquence") }
            .sorted { a, b in
                if a.quality != b.quality { return a.quality.rawValue > b.quality.rawValue }
                if (a.language == exact) != (b.language == exact) { return a.language == exact }
                return a.name < b.name
            }
    }

    /// Voices the person recorded of themselves. Empty until macOS lets this app use them.
    static func personalVoices() -> [AVSpeechSynthesisVoice] {
        AVSpeechSynthesisVoice.speechVoices().filter { $0.voiceTraits.contains(.isPersonalVoice) }
    }

    static func pick(_ id: String, for locale: Locale) -> AVSpeechSynthesisVoice? {
        let all = voices(for: locale)
        return (personalVoices() + all).first { $0.identifier == id } ?? automatic(all, locale)
    }

    /// The best downloaded voice, or the Mac's usual one when only basic voices are installed.
    private static func automatic(_ all: [AVSpeechSynthesisVoice], _ locale: Locale) -> AVSpeechSynthesisVoice? {
        if let best = all.first, best.quality != .default { return best }
        return AVSpeechSynthesisVoice(language: locale.identifier.replacingOccurrences(of: "_", with: "-")) ?? all.first
    }

    static func label(_ v: AVSpeechSynthesisVoice) -> String {
        if v.voiceTraits.contains(.isPersonalVoice) { return "\(v.name) (your voice)" }
        let place = Locale.current.localizedString(forRegionCode: String(v.language.suffix(2))) ?? v.language
        let base = v.name.components(separatedBy: " (")[0]
        return "\(base), \(place)" + (v.quality == .premium ? " (premium)" : v.quality == .enhanced ? " (enhanced)" : "")
    }
}
