import Foundation

enum AIProvider: String, Codable, CaseIterable, Identifiable {
    case onDevice, groq, claude
    var id: String { rawValue }
    var label: String {
        switch self {
        case .onDevice: "Built-in (free, private)"
        case .groq: "Groq (free, smarter)"
        case .claude: "Claude (paid, smartest)"
        }
    }
}

/// The service can't answer right now, but the on-device model still can.
struct CloudUnavailable: Error { let reason: String }

/// An online model that can stand in for the on-device one.
protocol CloudAI: Sendable {
    func answer(_ messages: [[String: Any]], now: String, onUpdate: (ClaudeClient.Reply, Bool) async -> Void) async throws -> ClaudeClient.Reply
    func command(_ instruction: String, selection: String?) async throws -> String
    func verify() async throws
}

extension ClaudeClient: CloudAI {
    func answer(_ messages: [[String: Any]], now: String, onUpdate: (Reply, Bool) async -> Void) async throws -> Reply {
        try await send(system: Self.askPrompt + " Search the web when the answer depends on current information.\n" + now, messages: messages,
                       effort: "medium", maxTokens: 16000, search: true, onUpdate: onUpdate)
    }
}

/// Groq's free plan, through its OpenAI-style API.
struct GroqClient: CloudAI {
    let key: String
    var session: URLSession = .claude

    /// Each model has its own daily allowance, so the second one takes over when the first runs out.
    static let models = ["openai/gpt-oss-120b", "openai/gpt-oss-20b"]
    /// The free plan allows about 8,000 tokens a minute, counting the reply. Roughly four characters to a token.
    static let maxCharacters = 16000

    func answer(_ messages: [[String: Any]], now: String, onUpdate: (ClaudeClient.Reply, Bool) async -> Void) async throws -> ClaudeClient.Reply {
        let system = ClaudeClient.askPrompt + " You can't look anything up, so say so when a question needs live information such as weather, news or prices.\n" + now
        func size(_ m: [String: Any]) -> Int { (m["content"] as? String ?? "").count }
        guard let last = messages.last, size(last) <= Self.maxCharacters else {
            throw FlowError("That's too much text for Groq's free plan. Select a smaller part.")
        }
        // Forget the oldest exchanges first; each one is a question and an answer.
        var kept = messages
        while kept.count > 2, kept.reduce(0, { $0 + size($1) }) > Self.maxCharacters { kept.removeFirst(2) }
        var reply = ClaudeClient.Reply()
        reply.text = try await chat(system, kept, effort: "medium", maxTokens: 2500, allowCutOff: true) { text in
            var part = ClaudeClient.Reply()
            part.text = text
            await onUpdate(part, false)
        }
        return reply
    }

    func command(_ instruction: String, selection: String?) async throws -> String {
        let length = selection?.count ?? 0
        guard length <= 11000 else { throw FlowError("That's too much text for Groq's free plan. Select a smaller part.") }
        let text = try await chat(ClaudeClient.editPrompt, [["role": "user", "content": ClaudeClient.editRequest(instruction, selection)]],
                                  effort: "low", maxTokens: 1500 + length / 3, allowCutOff: false) { _ in }
        return text.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    func verify() async throws {
        let (_, response) = try await connect { try await session.data(for: request("models")) }
        let status = (response as? HTTPURLResponse)?.statusCode ?? 0
        if status != 200 { throw failure(status) }
    }

    private func request(_ path: String) -> URLRequest {
        var r = URLRequest(url: URL(string: "https://api.groq.com/openai/v1/" + path)!)
        r.timeoutInterval = 30
        r.setValue("Bearer " + key, forHTTPHeaderField: "Authorization")
        return r
    }

    private func failure(_ status: Int) -> Error {
        switch status {
        case 401, 403: FlowError("Groq didn't accept your API key. Check it in Settings.")
        case 413: FlowError("That's too much text for Groq's free plan. Select a smaller part.")
        case 429: CloudUnavailable(reason: "Groq's free limit is used up for now")
        case 404: CloudUnavailable(reason: "Groq has changed its models")
        case 498...: CloudUnavailable(reason: "Groq is busy")
        default: FlowError("Groq returned an error (\(status)).")
        }
    }

    private func connect<T>(_ work: () async throws -> T) async throws -> T {
        do { return try await work() } catch let e as URLError {
            if e.code == .cancelled { throw CancellationError() }
            throw CloudUnavailable(reason: e.code == .notConnectedToInternet ? "You're offline" : "Couldn't reach Groq")
        }
    }

    private func chat(_ system: String, _ messages: [[String: Any]], effort: String, maxTokens: Int, allowCutOff: Bool,
                      onText: (String) async -> Void) async throws -> String {
        var problem: Error = CloudUnavailable(reason: "Groq is busy")
        for model in Self.models {
            var r = request("chat/completions")
            r.httpMethod = "POST"
            r.setValue("application/json", forHTTPHeaderField: "Content-Type")
            r.httpBody = try JSONSerialization.data(withJSONObject: [
                "model": model, "stream": true, "max_completion_tokens": maxTokens, "reasoning_effort": effort, "include_reasoning": false,
                "messages": [["role": "system", "content": system]] + messages,
            ] as [String: Any])
            do {
                let (bytes, response) = try await connect { [r] in try await session.bytes(for: r) }
                let status = (response as? HTTPURLResponse)?.statusCode ?? 0
                guard status == 200 else { throw failure(status) }
                let (text, end) = try await connect { try await read(bytes, onText: onText) }
                if end == "length", !allowCutOff { throw FlowError("That was too long to finish, so nothing was changed.") }
                if text.isEmpty { throw CloudUnavailable(reason: "Groq didn't answer") }
                return text
            } catch let e as CloudUnavailable { problem = e }
        }
        throw problem
    }

    private func read(_ bytes: URLSession.AsyncBytes, onText: (String) async -> Void) async throws -> (String, String) {
        var text = "", end = ""
        for try await line in bytes.lines {
            try Task.checkCancellation()
            guard line.hasPrefix("data:") else { continue }
            let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
            if payload == "[DONE]" { break }
            guard let o = try? JSONSerialization.jsonObject(with: Data(payload.utf8)) as? [String: Any] else { continue }
            if o["error"] != nil { throw CloudUnavailable(reason: "Groq had a problem partway through") }
            guard let choice = (o["choices"] as? [[String: Any]])?.first else { continue }
            if let part = (choice["delta"] as? [String: Any])?["content"] as? String, !part.isEmpty {
                text += part
                await onText(text)
            }
            if let why = choice["finish_reason"] as? String { end = why }
        }
        if end.isEmpty { throw CloudUnavailable(reason: "The connection to Groq dropped") }
        return (text, end)
    }
}
