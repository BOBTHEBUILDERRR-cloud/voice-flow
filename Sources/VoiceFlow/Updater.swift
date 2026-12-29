import AppKit
import Security

/// Installs new versions of the app. `build.sh` leaves each build in the app's own data folder,
/// so checking never needs the network or permission to read the Desktop.
@MainActor
final class Updater: ObservableObject {
    enum State: Equatable { case upToDate, available(String), installing, failed(String) }
    @Published private(set) var state = State.upToDate

    private let staged: URL
    private let installed: URL
    private var tried: String?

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
    var hasUpdate: Bool { if case .available = state { true } else { false } }

    /// Builds are numbered by date and time, such as 20261229.0931.
    static func describe(_ build: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyyMMdd.HHmm"
        guard let d = f.date(from: build) else { return "Build \(build)" }
        return "Built " + d.formatted(date: .abbreviated, time: .shortened)
    }

    func check(again: Bool = false) {
        if state == .installing { return }
        guard let mine = Self.info(installed), let new = Self.info(staged), new.id == mine.id,
              new.build.compare(mine.build, options: .numeric) == .orderedDescending else { state = .upToDate; return }
        if case .failed = state, !again, tried == new.build { return }     // keep the error on screen
        if state != .available(new.build) { state = .available(new.build) }
    }

    /// Replaces the installed app. The old one stays in place if anything goes wrong.
    func install() -> Bool {
        guard case .available(let build) = state else { return false }
        state = .installing
        tried = build
        do {
            try Self.verify(staged)
            let fm = FileManager.default
            let temp = try fm.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: installed, create: true)
            defer { try? fm.removeItem(at: temp) }
            let copy = temp.appendingPathComponent(installed.lastPathComponent)
            try fm.copyItem(at: staged, to: copy)
            try Self.verify(copy)
            _ = try fm.replaceItemAt(installed, withItemAt: copy)
            return true
        } catch {
            state = .failed("Couldn't update: \(error.localizedDescription)")
            return false
        }
    }

    /// Catches a half-copied or altered build.
    private static func verify(_ app: URL) throws {
        var code: SecStaticCode?
        let flags = SecCSFlags(rawValue: kSecCSStrictValidate | kSecCSCheckAllArchitectures)
        guard SecStaticCodeCreateWithPath(app as CFURL, [], &code) == errSecSuccess, let code,
              SecStaticCodeCheckValidity(code, flags, nil) == errSecSuccess else { throw FlowError("the new version is damaged. Build it again.") }
    }

    func installAndRestart() {
        guard install() else { return }
        do {
            try Self.reopen(installed, id: Self.info(installed)?.id ?? "", after: getpid())
            NSApp.terminate(nil)
        } catch { state = .failed("Updated. Quit and reopen Voice Flow to finish.") }
    }

    /// Waits for the old version to quit, then opens the new one. macOS ties Accessibility to the exact build,
    /// so the old entry is cleared for this app only; otherwise it looks switched on but does nothing.
    static func reopen(_ app: URL, id: String, after pid: Int32) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", #"while kill -0 "$1" 2>/dev/null; do sleep 0.2; done; /usr/bin/tccutil reset Accessibility "$2" >/dev/null 2>&1; exec /usr/bin/open "$3""#,
                       "sh", String(pid), id, app.path]
        try p.run()
    }

    func showInFinder() { NSWorkspace.shared.activateFileViewerSelecting([staged]) }
}
