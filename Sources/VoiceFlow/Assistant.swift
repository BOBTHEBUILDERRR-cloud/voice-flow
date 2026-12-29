import FoundationModels
import SwiftUI

/// Answers questions with the chosen AI and remembers the conversation until it's cleared.
@MainActor
final class Assistant: ObservableObject {
    struct Turn: Identifiable, Equatable {
        let id = UUID()
        let question: String
        var context: String?
        var answer = ""
        var failed = false
        var sources: [Source] = []
        var note: String?
    }

    @Published private(set) var turns: [Turn] = [] {
        didSet { if aloud, busy, let t = turns.last { speaker.feed(t.answer) } }
    }
    @Published private(set) var busy = false
    @Published private(set) var speaking = false
    /// True from a spoken question until its answer has been read out.
    @Published private(set) var aloud = false
    let speaker = Speaker()
    @Published private(set) var searching = false
    var cloud: () -> (any CloudAI)? = { nil }

    private var session: LanguageModelSession?
    private var task: Task<Void, Never>?

    private static let spokenStyle = "This answer will be read aloud, so reply the way a person would say it: one to three short sentences, " +
        "with no lists, symbols or links, unless they ask for more detail."

    init() {
        speaker.onChange = { [weak self] on in
            guard let self else { return }
            self.speaking = on
            if !on, !self.busy { self.aloud = false }
        }
    }

    private static let model = SystemLanguageModel.default

    private func newSession(recalling old: Turn?) -> LanguageModelSession {
        var text = """
        You are a knowledgeable, friendly assistant. Answer every question directly from your own general knowledge: \
        facts, explanations, ideas, writing, maths and advice. Questions are spoken, so allow for small transcription \
        mistakes. Be brief and use the language of the question. Use short paragraphs or a simple list, never headings \
        or tables. When asked for an opinion, a favourite or a recommendation, pick one and give a short reason. Never reply \
        that you are an AI, have no opinions or are unsure how to answer. Only for today's weather, \
        news, scores or prices, say that you can't look up live information.
        The current date and time is \(Date().formatted(date: .complete, time: .shortened)).
        """
        if let old { text += "\n\nEarlier they asked: \(old.question.prefix(500))\nYou answered: \(old.answer.prefix(1200))" }
        return LanguageModelSession(model: Self.model, instructions: text)
    }

    func ask(_ question: String, context: String? = nil, aloud: Bool = false) {
        let q = question.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty, !busy else { return }
        stopSpeaking()
        turns.append(Turn(question: q, context: context))
        if aloud { speaker.begin(); self.aloud = true }
        let client = cloud()
        if client == nil, let why = Cleaner.unavailableReason { finish(why, failed: true); return finishSpeaking() }
        busy = true
        task = Task {
            do {
                if let client { try await askCloud(client) } else { try await askOnDevice(fresh: false) }
                try Task.checkCancellation()
                if turns.last?.answer.isEmpty ?? true { finish("I couldn't come up with an answer to that.", failed: true) }
            } catch is CancellationError {
            } catch {
                if !Task.isCancelled { finish((error as? FlowError)?.errorDescription ?? "I can't answer that one. Try asking it another way.", failed: true) }
            }
            if !Task.isCancelled { busy = false; searching = false; finishSpeaking() }
        }
    }

    private func finishSpeaking() {
        guard aloud else { return }
        speaker.end(turns.last?.answer ?? "")
    }

    private func askOnDevice(fresh: Bool) async throws {
        guard let turn = turns.last else { return }
        let previous = turns.dropLast().last { !$0.failed && !$0.answer.isEmpty }
        let text = turn.context.map { "\(turn.question)\n\nThe question is about this selected text:\n\($0.prefix(6000))" } ?? turn.question
        let prompt = aloud ? text + "\n\n(\(Self.spokenStyle))" : text
        if fresh { session = newSession(recalling: previous) }
        do { try await stream(prompt) } catch {
            // A long conversation can outgrow the model, so carry on with only the latest exchange.
            try Task.checkCancellation()
            session = newSession(recalling: previous)
            try await stream(prompt)
        }
    }

    private func askCloud(_ client: any CloudAI) async throws {
        // Earlier turns go along as plain text, so follow-ups work even if the model changes in between.
        var messages: [[String: Any]] = []
        for t in turns.suffix(20) where !t.failed {
            let q = t.context.map { "<selected_text>\n\($0)\n</selected_text>\n\n\(t.question)" } ?? t.question
            messages.append(["role": "user", "content": q])
            if !t.answer.isEmpty { messages.append(["role": "assistant", "content": t.answer]) }
        }
        let now = "The current date and time is \(Date().formatted(date: .complete, time: .shortened))." + (aloud ? "\n" + Self.spokenStyle : "")
        let id = turns.last?.id
        do {
            _ = try await client.answer(messages, now: now) { [weak self] part, searching in
                await self?.show(part, searching: searching, for: id)
            }
        } catch let e as CloudUnavailable {
            try Task.checkCancellation()
            guard Cleaner.unavailableReason == nil, let i = turns.lastIndex(where: { $0.id == id }) else { throw FlowError(e.reason + ".") }
            turns[i].answer = ""
            turns[i].note = e.reason + ", so the built-in AI answered."
            try await askOnDevice(fresh: true)
        }
    }

    private func show(_ reply: ClaudeClient.Reply, searching: Bool, for id: UUID?) {
        guard busy, let i = turns.lastIndex(where: { $0.id == id }) else { return }
        turns[i].answer = reply.text
        turns[i].sources = reply.sources
        if self.searching != searching { self.searching = searching }
    }

    private func stream(_ prompt: String) async throws {
        let s = session ?? newSession(recalling: nil)
        session = s
        for try await part in s.streamResponse(to: prompt) {
            try Task.checkCancellation()
            if !turns.isEmpty { turns[turns.count - 1].answer = part.content }
        }
    }

    private func finish(_ text: String, failed: Bool) {
        guard !turns.isEmpty else { return }
        turns[turns.count - 1].answer = text
        turns[turns.count - 1].failed = failed
    }

    func stop() {
        stopSpeaking()
        guard busy else { return }
        task?.cancel()
        session = newSession(recalling: turns.last)
        if turns.last?.answer.isEmpty ?? false { finish("Stopped.", failed: true) }
        busy = false
        searching = false
    }

    func clear() {
        stop()
        stopSpeaking()
        turns = []
        session = nil
    }

    func waitUntilDone() async { await task?.value }

    // MARK: Reading aloud

    func toggleSpeaking() {
        if speaking { return stopSpeaking() }
        guard let t = turns.last?.answer, !t.isEmpty else { return }
        speaker.begin()
        speaker.end(t)
    }

    /// Goes quiet. An answer that's still being written carries on in the chat.
    func stopSpeaking() {
        aloud = false
        speaker.stop()
    }
}
