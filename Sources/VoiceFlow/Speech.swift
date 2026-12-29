import AVFoundation
import CoreAudio
import Speech

struct FlowError: LocalizedError {
    let errorDescription: String?
    init(_ s: String) { errorDescription = s }
}

/// One dictation, transcribed on-device while the person is still talking.
final class LiveTranscriber: @unchecked Sendable {
    static let options = SpeechAnalyzer.Options(priority: .userInitiated, modelRetention: .processLifetime)

    private let analyzer: SpeechAnalyzer
    private let input: AsyncStream<AnalyzerInput>.Continuation
    private let lock = NSLock()
    private var final = ""
    private var startTask: Task<Void, Error>!
    private var resultsTask: Task<Void, Error>!

    static func makeTranscriber(_ locale: Locale) -> SpeechTranscriber {
        SpeechTranscriber(locale: locale, transcriptionOptions: [], reportingOptions: [.volatileResults], attributeOptions: [])
    }

    static func resolveLocale(_ id: String) async -> Locale {
        let wanted = id.isEmpty ? Locale.current : Locale(identifier: id)
        return await SpeechTranscriber.supportedLocale(equivalentTo: wanted) ?? Locale(identifier: "en_US")
    }

    /// Downloads the language if needed and loads the model. Returns the audio format to feed it.
    static func prepare(_ locale: Locale) async throws -> AVAudioFormat {
        let t = makeTranscriber(locale)
        if let request = try await AssetInventory.assetInstallationRequest(supporting: [t]) {
            try await request.downloadAndInstall()
        }
        guard let format = await SpeechAnalyzer.bestAvailableAudioFormat(compatibleWith: [t]) else {
            throw FlowError("Speech recognition isn't available for this language.")
        }
        let analyzer = SpeechAnalyzer(modules: [t], options: options)
        try await analyzer.prepareToAnalyze(in: format)
        await analyzer.cancelAndFinishNow()
        return format
    }

    init(locale: Locale, vocabulary: [String], onPartial: @escaping @Sendable (String) -> Void) {
        let transcriber = Self.makeTranscriber(locale)
        let analyzer = SpeechAnalyzer(modules: [transcriber], options: Self.options)
        self.analyzer = analyzer
        let (stream, continuation) = AsyncStream<AnalyzerInput>.makeStream()
        input = continuation
        resultsTask = Task { [weak self] in
            for try await r in transcriber.results {
                guard let self else { return }
                let text = String(r.text.characters)
                let shown = self.lock.withLock {
                    if r.isFinal { self.final += text; return self.final }
                    return self.final + text
                }
                onPartial(shown)
            }
        }
        startTask = Task {
            if !vocabulary.isEmpty {
                let context = AnalysisContext()
                context.contextualStrings[.general] = vocabulary
                try await analyzer.setContext(context)
            }
            try await analyzer.start(inputSequence: stream)
        }
    }

    func append(_ b: AVAudioPCMBuffer) { input.yield(AnalyzerInput(buffer: b)) }

    func finish() async throws -> String {
        input.finish()
        do {
            try await withTimeout(20) { [self] in
                try await startTask.value
                try await analyzer.finalizeAndFinishThroughEndOfInput()
                try await resultsTask.value
            }
        } catch {
            cancel()
            let partial = lock.withLock { final }
            if partial.isEmpty { throw error }     // otherwise keep what was already recognised
        }
        return lock.withLock { final }.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    func cancel() {
        input.finish()
        startTask.cancel()
        resultsTask.cancel()
        Task { [analyzer] in await analyzer.cancelAndFinishNow() }
    }
}

/// Converts whatever the source produces to the format the recogniser wants.
final class BufferConverter {
    private let target: AVAudioFormat
    private var converter: AVAudioConverter?
    init(target: AVAudioFormat) { self.target = target }

    func convert(_ b: AVAudioPCMBuffer) -> AVAudioPCMBuffer? {
        if converter?.inputFormat != b.format {
            converter = AVAudioConverter(from: b.format, to: target)
            converter?.primeMethod = .none
        }
        let capacity = AVAudioFrameCount(Double(b.frameLength) * target.sampleRate / b.format.sampleRate) + 32
        guard let converter, let out = AVAudioPCMBuffer(pcmFormat: target, frameCapacity: capacity) else { return nil }
        var used = false
        var error: NSError?
        converter.convert(to: out, error: &error) { _, status in
            if used { status.pointee = .noDataNow; return nil }
            used = true
            status.pointee = .haveData
            return b
        }
        return error == nil && out.frameLength > 0 ? out : nil
    }
}

final class Recorder: @unchecked Sendable {
    private let queue = DispatchQueue(label: "recorder", qos: .userInteractive)
    private var engine: AVAudioEngine?

    func start(format: AVAudioFormat, deviceUID: String, onBuffer: @escaping (AVAudioPCMBuffer) -> Void,
               onLevel: @escaping @Sendable (Float) -> Void) async throws {
        try await withCheckedThrowingContinuation { (c: CheckedContinuation<Void, Error>) in
            queue.async { [self] in
                do {
                    halt()
                    let engine = AVAudioEngine()
                    let node = engine.inputNode
                    // A chosen microphone that's unplugged falls back to the system default.
                    if !deviceUID.isEmpty, var id = AudioDevices.id(forUID: deviceUID), let unit = node.audioUnit {
                        AudioUnitSetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0,
                                             &id, UInt32(MemoryLayout<AudioDeviceID>.size))
                    }
                    guard node.inputFormat(forBus: 0).sampleRate > 0 else { throw FlowError("No microphone found.") }
                    let converter = BufferConverter(target: format)
                    node.installTap(onBus: 0, bufferSize: 2048, format: nil) { buffer, _ in
                        onLevel(Self.level(buffer))
                        if let b = converter.convert(buffer) { onBuffer(b) }
                    }
                    engine.prepare()
                    try engine.start()
                    self.engine = engine
                    c.resume()
                } catch { c.resume(throwing: error) }
            }
        }
    }

    func stop() async {
        await withCheckedContinuation { c in queue.async { self.halt(); c.resume() } }
    }

    private func halt() {
        engine?.inputNode.removeTap(onBus: 0)
        engine?.stop()
        engine = nil
    }

    static func level(_ b: AVAudioPCMBuffer) -> Float {
        guard let d = b.floatChannelData?[0], b.frameLength > 0 else { return 0 }
        var sum: Float = 0
        for i in 0..<Int(b.frameLength) { sum += d[i * b.stride] * d[i * b.stride] }
        let db = 10 * log10(max(sum / Float(b.frameLength), 1e-9))
        return min(1, max(0, (db + 55) / 40))
    }
}

enum AudioDevices {
    static var microphones: [(uid: String, name: String)] {
        AVCaptureDevice.DiscoverySession(deviceTypes: [.microphone, .external], mediaType: .audio, position: .unspecified)
            .devices.map { ($0.uniqueID, $0.localizedName) }
    }

    private static func address(_ s: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: s, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }

    static func id(forUID uid: String) -> AudioDeviceID? {
        var a = address(kAudioHardwarePropertyTranslateUIDToDevice)
        var cf = uid as CFString
        var id = AudioDeviceID(0)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        let status = withUnsafeMutablePointer(to: &cf) {
            AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, UInt32(MemoryLayout<CFString>.size), $0, &size, &id)
        }
        return status == noErr && id != 0 ? id : nil
    }

    /// Mutes the current speakers. Returns the device to unmute later, or nil if nothing changed.
    static func muteOutput() -> AudioDeviceID? {
        var a = address(kAudioHardwarePropertyDefaultOutputDevice)
        var id = AudioDeviceID(0)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, 0, nil, &size, &id) == noErr else { return nil }
        var m = address(kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput)
        var muted: UInt32 = 0
        size = 4
        guard AudioObjectGetPropertyData(id, &m, 0, nil, &size, &muted) == noErr, muted == 0 else { return nil }
        return setMute(id, true) ? id : nil
    }

    @discardableResult
    static func setMute(_ id: AudioDeviceID, _ on: Bool) -> Bool {
        var m = address(kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput)
        var v: UInt32 = on ? 1 : 0
        return AudioObjectSetPropertyData(id, &m, 0, nil, 4, &v) == noErr
    }
}

extension LiveTranscriber {
    static func supported() async -> [Locale] { await SpeechTranscriber.supportedLocales }
}
