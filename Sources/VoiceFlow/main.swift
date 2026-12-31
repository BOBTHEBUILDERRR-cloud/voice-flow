import AppKit

#if DEBUG
if CommandLine.arguments.contains("--check") {
    Task { @MainActor in await Checks.run(CommandLine.arguments) }
    RunLoop.main.run()
}
#endif

if CommandLine.arguments.contains(APIKey.receive) { exit(APIKey.receiveKeys()) }

MainActor.assumeIsolated {
    let delegate = AppDelegate()
    let app = NSApplication.shared
    app.delegate = delegate
    withExtendedLifetime(delegate) { app.run() }
}
