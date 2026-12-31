import AppKit
import CryptoKit
import Security

/// The newest published version, as listed on the website.
struct Release: Codable, Equatable {
    var version: String
    var build: String
    var url: URL
    var sha256: String

    static let list = URL(string: "https://bobthebuilderrr-cloud.github.io/voice-flow/updates.json")!
    static let home = "https://github.com/BOBTHEBUILDERRR-cloud/voice-flow/releases/download/"

    static func read(_ data: Data) throws -> Release {
        struct List: Decodable { var mac: Release }
        let r = try JSONDecoder().decode(List.self, from: data).mac
        guard r.url.absoluteString.hasPrefix(home) else { throw FlowError("the new version is in an unexpected place.") }
        return r
    }
}

/// Finds, downloads and installs new versions of the app. Each one waits in the app's own data folder
/// until it's installed. `build.sh` leaves builds made on this Mac in the same place.
@MainActor
final class Updater: ObservableObject {
    enum State: Equatable { case upToDate, downloading, available(String), installing, failed(String) }
    @Published private(set) var state = State.upToDate

    private let staged: URL
    private let installed: URL
    private var tried: String?
    private var looking = false

    init(staged: URL = Store.defaultFolder.appendingPathComponent("Update/Voice Flow.app"), installed: URL = Bundle.main.bundleURL) {
        self.staged = staged
        self.installed = installed
    }

    /// Reads the file each time; Bundle would keep returning the first version it saw.
    nonisolated static func info(_ app: URL) -> (id: String, build: String)? {
        guard let d = NSDictionary(contentsOf: app.appendingPathComponent("Contents/Info.plist")),
              let id = d["CFBundleIdentifier"] as? String, let build = d["CFBundleVersion"] as? String else { return nil }
        return (id, build)
    }

    var currentBuild: String { Self.info(installed)?.build ?? "development" }
    var version: String { NSDictionary(contentsOf: installed.appendingPathComponent("Contents/Info.plist"))?["CFBundleShortVersionString"] as? String ?? "?" }
    var hasUpdate: Bool { if case .available = state { true } else { false } }

    /// Builds are numbered by date and time, such as 20261229.0931.
    static func describe(_ build: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "UTC")
        f.dateFormat = "yyyyMMdd.HHmm"
        guard let d = f.date(from: build) else { return "Build \(build)" }
        return "Built " + d.formatted(date: .abbreviated, time: .shortened)
    }

    func check(again: Bool = false) {
        if state == .installing || state == .downloading { return }
        guard let mine = Self.info(installed), let new = Self.info(staged), new.id == mine.id,
              new.build.compare(mine.build, options: .numeric) == .orderedDescending else { state = .upToDate; return }
        if case .failed = state, !again, tried == new.build { return }     // keep the error on screen
        if state != .available(new.build) { state = .available(new.build) }
    }

    /// Asks the website for a newer version and downloads it. Problems are only shown to someone who asked.
    func look(asked: Bool = false) async {
        guard !looking, state != .installing, let mine = Self.info(installed) else { return }
        looking = true
        defer { looking = false }
        do {
            let request = URLRequest(url: Release.list, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
            let (data, response) = try await URLSession.shared.data(for: request)
            guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw FlowError("the website didn't answer. Try again later.") }
            let new = try Release.read(data)
            func newer(than b: String) -> Bool { new.build.compare(b, options: .numeric) == .orderedDescending }
            if newer(than: mine.build), newer(than: Self.info(staged)?.build ?? "0") {
                state = .downloading
                let (zip, answer) = try await URLSession.shared.download(from: new.url)
                defer { try? FileManager.default.removeItem(at: zip) }
                guard (answer as? HTTPURLResponse)?.statusCode == 200 else { throw FlowError("the download didn't start. Try again later.") }
                try await Self.stage(zip, new, at: staged)
            }
            state = .upToDate
            check(again: asked)
        } catch {
            state = .upToDate
            check()
            if asked, !hasUpdate { state = .failed("Couldn't check for updates: \(error.localizedDescription)") }
        }
    }

    /// Checks the download and unpacks it next to where it will wait.
    nonisolated static func stage(_ zip: URL, _ new: Release, at staged: URL) async throws {
        let hash = SHA256.hash(data: try Data(contentsOf: zip)).map { String(format: "%02x", $0) }.joined()
        guard hash == new.sha256.lowercased() else { throw FlowError("the download was damaged. Try again.") }
        let fm = FileManager.default
        let folder = staged.deletingLastPathComponent().appendingPathComponent("download")
        try? fm.removeItem(at: folder)
        try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: folder) }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        p.arguments = ["-x", "-k", zip.path, folder.path]
        try p.run()
        p.waitUntilExit()
        let app = folder.appendingPathComponent(staged.lastPathComponent)
        guard p.terminationStatus == 0, info(app)?.build == new.build else { throw FlowError("the download couldn't be opened. Try again.") }
        try? fm.removeItem(at: staged)
        try fm.moveItem(at: app, to: staged)
    }

    /// Replaces the installed app. The old one stays in place if anything goes wrong.
    func install() -> Bool {
        guard case .available(let build) = state else { return false }
        state = .installing
        tried = build
        do {
            // Opened straight from Downloads, macOS runs a hidden copy that can't be replaced.
            if installed.path.contains("/AppTranslocation/") { throw FlowError("move Voice Flow to your Applications folder first, then open it from there.") }
            let signer = Self.signer(of: installed)
            keepsPermissions = signer != nil
            try Self.verify(staged, signer)
            let fm = FileManager.default
            let temp = try fm.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: installed, create: true)
            defer { try? fm.removeItem(at: temp) }
            let copy = temp.appendingPathComponent(installed.lastPathComponent)
            try fm.copyItem(at: staged, to: copy)
            try Self.verify(copy, signer)
            _ = try fm.replaceItemAt(installed, withItemAt: copy)
            return true
        } catch {
            state = .failed("Couldn't update: \(error.localizedDescription)")
            return false
        }
    }

    /// Whether updating this copy keeps its permissions.
    lazy var canKeepPermissions = Self.signer(of: installed) != nil

    /// True when the new version is signed with the same key, which is how macOS knows it's the same app.
    private(set) var keepsPermissions = false

    /// What macOS checks before letting a new version keep the old one's permissions.
    /// Nil for builds that were never signed with a key: each of those counts as a different app.
    nonisolated static func signer(of app: URL) -> SecRequirement? {
        var code: SecStaticCode?, rule: SecRequirement?, text: CFString?
        guard SecStaticCodeCreateWithPath(app as CFURL, [], &code) == errSecSuccess, let code,
              SecCodeCopyDesignatedRequirement(code, [], &rule) == errSecSuccess, let rule,
              SecRequirementCopyString(rule, [], &text) == errSecSuccess, let text, (text as String).contains("certificate") else { return nil }
        return rule
    }

    /// Catches a half-copied or altered build, and one made by somebody else.
    private static func verify(_ app: URL, _ signer: SecRequirement?) throws {
        var code: SecStaticCode?
        let flags = SecCSFlags(rawValue: kSecCSStrictValidate | kSecCSCheckAllArchitectures)
        guard SecStaticCodeCreateWithPath(app as CFURL, [], &code) == errSecSuccess, let code,
              SecStaticCodeCheckValidity(code, flags, signer) == errSecSuccess else { throw FlowError("the new version is damaged or wasn't made by Voice Flow. Download it again from the website.") }
    }

    func installAndRestart(quietly: Bool = false, keys: [APIKey] = []) {
        guard install() else { return }
        if keepsPermissions { APIKey.handOver(keys, to: installed) }
        do {
            try Self.reopen(installed, id: Self.info(installed)?.id ?? "", after: getpid(), reset: !keepsPermissions, quietly: quietly)
            NSApp.terminate(nil)
        } catch { state = .failed("Updated. Quit and reopen Voice Flow to finish.") }
    }

    /// Waits for the old version to quit, then opens the new one. "reset" clears this app's old Accessibility entry,
    /// for when macOS sees the new version as a different app: the entry would look switched on but do nothing.
    static func reopen(_ app: URL, id: String, after pid: Int32, reset: Bool, quietly: Bool = false) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", #"while kill -0 "$1" 2>/dev/null; do sleep 0.2; done; [ "$4" = reset ] && /usr/bin/tccutil reset Accessibility "$2" >/dev/null 2>&1; if [ "$5" = quietly ]; then exec /usr/bin/open "$3" --args --quiet; fi; exec /usr/bin/open "$3""#,
                       "sh", String(pid), id, app.path, reset ? "reset" : "keep", quietly ? "quietly" : "open"]
        try p.run()
    }

    /// Versions up to 1.1.1 weren't signed with a key, so what macOS remembers about them no longer fits.
    /// Clears that once, so turning Accessibility on works the first time.
    func forgetUnsignedVersions() {
        let done = "clearedUnsignedPermission"
        guard !UserDefaults.standard.bool(forKey: done), Self.signer(of: installed) != nil, let id = Self.info(installed)?.id else { return }
        UserDefaults.standard.set(true, forKey: done)
        if AXIsProcessTrusted() { return }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/tccutil")
        p.arguments = ["reset", "Accessibility", id]
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        try? p.run()
    }
}
