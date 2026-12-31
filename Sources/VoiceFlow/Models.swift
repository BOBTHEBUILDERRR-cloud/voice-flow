import Foundation

enum HotkeyChoice: String, Codable, CaseIterable, Identifiable {
    case rightOption, rightCommand, fn
    var id: String { rawValue }
    var label: String {
        switch self {
        case .fn: "fn 🌐"
        case .rightOption: "Right ⌥"
        case .rightCommand: "Right ⌘"
        }
    }
    var keyCode: Int64 {
        switch self {
        case .fn: 63
        case .rightOption: 61
        case .rightCommand: 54
        }
    }
    /// Bit set in the event flags while this physical key is down.
    var mask: UInt64 {
        switch self {
        case .fn: 0x800000
        case .rightOption: 0x40
        case .rightCommand: 0x10
        }
    }
}

/// What to do with the words once they're recognised.
enum Mode: String { case dictate, edit, ask }

enum Tone: String, Codable, CaseIterable, Identifiable {
    case formal, casual, veryCasual
    var id: String { rawValue }
    var label: String {
        switch self {
        case .formal: "Formal"
        case .casual: "Casual"
        case .veryCasual: "Very casual"
        }
    }
    var detail: String {
        switch self {
        case .formal: "Full caps and punctuation"
        case .casual: "Drops the last period on short messages"
        case .veryCasual: "All lowercase, relaxed punctuation"
        }
    }
}

enum AppCategory: String, Codable, CaseIterable, Identifiable {
    case personal, work, email, other
    var id: String { rawValue }
    var label: String {
        switch self {
        case .personal: "Personal messages"
        case .work: "Work messages"
        case .email: "Email"
        case .other: "Everything else"
        }
    }
    var examples: String {
        switch self {
        case .personal: "Messages, WhatsApp, Discord, Telegram"
        case .work: "Slack, Teams, Zoom"
        case .email: "Mail, Outlook, Gmail"
        case .other: "Notes, docs, code editors, browsers"
        }
    }
    var icon: String {
        switch self {
        case .personal: "bubble.left.and.bubble.right"
        case .work: "briefcase"
        case .email: "envelope"
        case .other: "square.grid.2x2"
        }
    }

    static func detect(bundleID: String, windowTitle: String) -> AppCategory {
        let id = bundleID.lowercased()
        func has(_ keys: [String], in s: String) -> Bool { keys.contains { s.contains($0) } }
        if has(["mobilesms", "whatsapp", "telegram", "discord", "signal", "messenger"], in: id) { return .personal }
        if has(["slack", "teams", "zoom.xos"], in: id) { return .work }
        if has(["com.apple.mail", "outlook", "spark", "superhuman", "airmail"], in: id) { return .email }
        if has(["safari", "chrome", "firefox", "thebrowser", "edgemac", "brave"], in: id) {
            let t = windowTitle.lowercased()
            if has(["gmail", "outlook", "proton mail"], in: t) { return .email }
            if has(["whatsapp", "messenger", "discord", "telegram"], in: t) { return .personal }
            if has(["slack", "microsoft teams"], in: t) { return .work }
        }
        return .other
    }
}

enum Retention: String, Codable, CaseIterable, Identifiable {
    case forever, month, day, never
    var id: String { rawValue }
    var label: String {
        switch self {
        case .forever: "Forever"
        case .month: "30 days"
        case .day: "24 hours"
        case .never: "Don't save"
        }
    }
    var seconds: TimeInterval? {
        switch self {
        case .forever: nil
        case .month: 30 * 86400
        case .day: 86400
        case .never: 0
        }
    }
}

struct Settings: Codable, Equatable {
    var hotkey = HotkeyChoice.rightOption
    var localeID = ""              // empty = follow the Mac's language
    var microphoneUID = ""         // empty = system default
    var aiCleanup = true
    var sounds = true
    var muteWhileDictating = false
    var showIdlePill = true
    var autoUpdate = true          // install new versions while the Mac is idle
    var livePreview = true
    var retention = Retention.forever
    var claudeModel = ClaudeModel.opus
    var speakAnswers = true
    var voiceID = ""               // empty = best one installed
    var usePersonalVoice = false   // ask macOS for it again if an update resets the permission
    var provider: AIProvider?      // nil until the person picks one
    var tones: [String: Tone] = [
        AppCategory.personal.rawValue: .casual,
        AppCategory.work.rawValue: .casual,
        AppCategory.email.rawValue: .formal,
        AppCategory.other.rawValue: .formal,
    ]
    func tone(for c: AppCategory) -> Tone { tones[c.rawValue] ?? .formal }
}

struct HistoryEntry: Codable, Identifiable, Equatable {
    var id = UUID()
    var date = Date()
    var raw: String
    var text: String
    var app: String
    var seconds: Double
    var isCommand = false
}

struct DictionaryEntry: Codable, Identifiable, Equatable {
    var id = UUID()
    var term: String
    var heardAs: [String] = []
}

struct Snippet: Codable, Identifiable, Equatable {
    var id = UUID()
    var trigger: String
    var expansion: String
}

struct Note: Codable, Identifiable, Equatable {
    var id = UUID()
    var modified = Date()
    var text = ""
    var title: String {
        let first = text.split(separator: "\n").first.map(String.init)?.trimmingCharacters(in: .whitespaces) ?? ""
        return first.isEmpty ? "New note" : first
    }
}

struct DayStat: Codable, Equatable {
    var words = 0
    var seconds = 0.0
}
