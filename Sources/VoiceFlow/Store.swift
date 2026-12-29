import Foundation
import SwiftUI

/// Everything the app remembers, saved as JSON files on this Mac only.
@MainActor
final class Store: ObservableObject {
    @Published var settings = Settings() { didSet { if settings != oldValue { changed("settings") } } }
    @Published var history: [HistoryEntry] = [] { didSet { changed("history") } }
    @Published var dictionary: [DictionaryEntry] = [] { didSet { changed("dictionary") } }
    @Published var snippets: [Snippet] = [] { didSet { changed("snippets") } }
    @Published var notes: [Note] = [] { didSet { changed("notes") } }
    @Published var stats: [String: DayStat] = [:] { didSet { changed("stats") } }
    @Published var saveError: String?

    let folder: URL
    private var dirty: Set<String> = []
    private var saveTask: Task<Void, Never>?
    private var loading = true

    nonisolated static var defaultFolder: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("VoiceFlow", isDirectory: true)
    }

    init(folder: URL = Store.defaultFolder) {
        self.folder = folder
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true,
                                                 attributes: [.posixPermissions: 0o700])
        settings = loadSettings()
        history = load("history") ?? []
        dictionary = load("dictionary") ?? []
        snippets = load("snippets") ?? []
        notes = load("notes") ?? []
        stats = load("stats") ?? [:]
        loading = false
        pruneHistory()
    }

    private func url(_ name: String) -> URL { folder.appendingPathComponent(name + ".json") }

    private func load<T: Decodable>(_ name: String) -> T? {
        guard let data = try? Data(contentsOf: url(name)) else { return nil }
        if let value = try? JSONDecoder().decode(T.self, from: data) { return value }
        setAside(name)
        return nil
    }

    /// Never overwrite a file we could not read: keep it next to the new one.
    private func setAside(_ name: String) {
        let copy = folder.appendingPathComponent("\(name)-unreadable-\(Int(Date().timeIntervalSince1970)).json")
        try? FileManager.default.moveItem(at: url(name), to: copy)
    }

    /// Merges saved values over the defaults, so settings added later don't reset the rest.
    private func loadSettings() -> Settings {
        guard let data = try? Data(contentsOf: url("settings")) else { return Settings() }
        if let saved = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
           let base = try? JSONEncoder().encode(Settings()),
           var merged = try? JSONSerialization.jsonObject(with: base) as? [String: Any] {
            merged.merge(saved) { _, new in new }
            if let d = try? JSONSerialization.data(withJSONObject: merged),
               let s = try? JSONDecoder().decode(Settings.self, from: d) { return s }
        }
        setAside("settings")
        return Settings()
    }

    private func changed(_ name: String) {
        guard !loading else { return }
        dirty.insert(name)
        saveTask?.cancel()
        saveTask = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(400))
            if !Task.isCancelled { self?.flush() }
        }
    }

    func flush() {
        for name in dirty {
            do {
                let e = JSONEncoder()
                let data: Data
                switch name {
                case "settings": data = try e.encode(settings)
                case "history": data = try e.encode(history)
                case "dictionary": data = try e.encode(dictionary)
                case "snippets": data = try e.encode(snippets)
                case "notes": data = try e.encode(notes)
                default: data = try e.encode(stats)
                }
                try data.write(to: url(name), options: .atomic)
                try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: url(name).path)
                dirty.remove(name)
                saveError = nil
            } catch {
                saveError = "Couldn't save \(name): \(error.localizedDescription)"
            }
        }
    }

    // MARK: History and stats

    func record(_ entry: HistoryEntry) {
        let key = Self.dayKey(entry.date)
        var day = stats[key] ?? DayStat()
        day.words += TextRules.wordCount(entry.text)
        day.seconds += entry.seconds
        stats[key] = day
        if settings.retention != .never { history.insert(entry, at: 0) }
        pruneHistory()
    }

    func pruneHistory(now: Date = Date()) {
        guard let keep = settings.retention.seconds else { return }
        let kept = history.filter { now.timeIntervalSince($0.date) < keep }
        if kept.count != history.count { history = kept }
    }

    static func dayKey(_ d: Date) -> String {
        let c = Calendar.current.dateComponents([.year, .month, .day], from: d)
        return String(format: "%04d-%02d-%02d", c.year!, c.month!, c.day!)
    }

    var totalWords: Int { stats.values.reduce(0) { $0 + $1.words } }
    var totalSeconds: Double { stats.values.reduce(0) { $0 + $1.seconds } }
    var wordsPerMinute: Int { totalSeconds < 1 ? 0 : Int(Double(totalWords) / (totalSeconds / 60)) }
    /// Compared with typing the same words at 40 wpm.
    var minutesSaved: Int { max(0, Int(Double(totalWords) / 40 - totalSeconds / 60)) }

    func streak(now: Date = Date()) -> Int {
        let cal = Calendar.current
        var day = now
        if stats[Self.dayKey(day)] == nil { day = cal.date(byAdding: .day, value: -1, to: day)! }
        var n = 0
        while stats[Self.dayKey(day)] != nil {
            n += 1
            day = cal.date(byAdding: .day, value: -1, to: day)!
        }
        return n
    }
}
