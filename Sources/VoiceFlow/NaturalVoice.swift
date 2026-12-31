import AVFoundation
import FluidAudio

/// A neural voice (Kyutai's PocketTTS) that runs on this Mac and sounds like a person talking.
/// English only. It downloads once; until then, or if it fails, Apple's voices are used.
@MainActor
final class NaturalVoice: ObservableObject {
    enum State: Equatable { case off, downloading(Double), loading, ready, failed(String) }
    @Published private(set) var state = State.off

    static let prefix = "natural:"
    static let voices = ["alba", "anna", "eve", "jane", "george", "michael", "paul"]
    static func id(_ voice: String) -> String { prefix + voice }

    /// Called when everything has been heard, with any sentences it couldn't say.
    var onDone: ([String]) -> Void = { _ in }

    private static let sampleRate = 24000.0
    private let folder: URL
    private var manager: PocketTtsManager?
    private let engine = AVAudioEngine()
    private let player = AVAudioPlayerNode()
    private let format = AVAudioFormat(standardFormatWithSampleRate: NaturalVoice.sampleRate, channels: 1)!
    private var current: Run?
    /// Checks turn this down so nothing is heard.
    var volume: Float = 1 { didSet { engine.mainMixerNode.outputVolume = volume } }

    /// One answer being read out.
    private final class Run {
        let text: AsyncStream<String>, input: AsyncStream<String>.Continuation
        var sentences: [String] = []
        var reached = -1            // the last sentence that made sound
        var playing = 0             // pieces of audio not heard yet
        var written = false         // no more audio is coming
        var task: Task<Void, Never>?
        init() { (text, input) = AsyncStream.makeStream() }
    }

    init(folder: URL = Store.defaultFolder.appendingPathComponent("Voice", isDirectory: true)) {
        self.folder = folder
        engine.attach(player)
        engine.connect(player, to: engine.mainMixerNode, format: format)
        // Plugging in headphones stops the engine, so carry on with the new output.
        NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange, object: engine, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, let run = self.current, run.playing > 0 else { return }
                try? self.engine.start()
                if self.engine.isRunning { self.player.play() }
            }
        }
    }

    /// Downloads the voice if needed and loads it.
    func prepare() async {
        switch state {
        case .off, .failed: break
        default: return
        }
        state = .downloading(0)
        do {
            _ = try await PocketTtsResourceDownloader.ensureModels(language: .english, directory: folder) { [weak self] p in
                Task { @MainActor in
                    if let self, case .downloading = self.state { self.state = .downloading(p.fractionCompleted) }
                }
            }
            state = .loading
            let m = PocketTtsManager(directory: folder)
            try await m.initialize()
            // The first words take seconds to make, so get that over with before anyone is waiting.
            _ = try await m.synthesize(text: "Hello there.", voice: Self.voices[0])
            manager = m
            state = .ready
        } catch {
            state = .failed(error.localizedDescription)
        }
    }

    func begin(voice: String) {
        stop()
        guard let manager else { return }
        let run = Run()
        current = run
        run.task = Task { [weak self] in
            do {
                let session = try await manager.makeSession(voice: voice)
                let feeding = Task {
                    for await sentence in run.text { session.enqueue(sentence) }
                    session.finish()
                }
                defer { feeding.cancel() }
                for try await frame in session.frames {
                    guard let self, self.current === run else { break }
                    run.reached = max(run.reached, frame.utteranceIndex ?? 0)
                    try self.play(frame.samples, for: run)
                }
                await session.cancel()
            } catch {
                NSLog("Natural voice stopped: \(error)")
            }
            run.written = true
            self?.settle(run)
        }
    }

    func say(_ sentence: String) {
        guard let current else { return }
        current.sentences.append(sentence)
        current.input.yield(sentence)
    }

    func end() { current?.input.finish() }

    func stop() {
        guard let run = current else { return }
        current = nil
        run.input.finish()
        run.task?.cancel()
        player.stop()
        engine.stop()
    }

    private func play(_ samples: [Float], for run: Run) throws {
        guard !samples.isEmpty, let b = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(samples.count)) else { return }
        b.frameLength = b.frameCapacity
        samples.withUnsafeBufferPointer { b.floatChannelData![0].update(from: $0.baseAddress!, count: samples.count) }
        if !engine.isRunning { try engine.start() }
        run.playing += 1
        player.scheduleBuffer(b, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            Task { @MainActor in
                run.playing -= 1
                self?.settle(run)
            }
        }
        if !player.isPlaying { player.play() }
    }

    private func settle(_ run: Run) {
        guard current === run, run.written, run.playing == 0 else { return }
        let missed = Array(run.sentences.dropFirst(run.reached + 1))
        stop()
        onDone(missed)
    }
}
