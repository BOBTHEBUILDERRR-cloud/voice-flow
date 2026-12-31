import AppKit
import Combine
import SwiftUI

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate, NSMenuDelegate {
    private let store = Store()
    private lazy var controller = Controller(store: store)
    private var window: NSWindow?
    private var pill: PillWindow?
    private var status: NSStatusItem?
    private var watcher: AnyCancellable?

    func applicationDidFinishLaunching(_ n: Notification) {
        NSApp.mainMenu = Self.mainMenu()
        controller.openWindow = { [weak self] in self?.showWindow() }
        controller.windowIsOpen = { [weak self] in self?.window?.isVisible == true || self?.window?.isMiniaturized == true }
        controller.launch()
        pill = PillWindow(controller)

        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let menu = NSMenu()
        menu.delegate = self
        item.menu = menu
        status = item
        watcher = controller.$phase.sink { [weak item] p in
            item?.button?.image = NSImage(systemSymbolName: p == .listening ? "waveform.circle.fill" : "waveform",
                                          accessibilityDescription: p == .listening ? "Voice Flow, listening" : "Voice Flow")
        }

        // Stay out of the way when opened at login or by an automatic update, unless something still needs setting up.
        let event = NSAppleEventManager.shared().currentAppleEvent
        let atLogin = event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        let quiet = atLogin || CommandLine.arguments.contains("--quiet")
        if !quiet || !controller.micAllowed || !controller.accessibilityAllowed { showWindow() }
    }

    func applicationWillTerminate(_ n: Notification) {
        controller.unmute()
        store.flush()
    }

    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows: Bool) -> Bool { showWindow(); return true }
    func applicationShouldTerminateAfterLastWindowClosed(_ s: NSApplication) -> Bool { false }

    @objc func showWindow() {
        controller.updater.check()
        if window == nil {
            let w = NSWindow(contentRect: CGRect(x: 0, y: 0, width: 940, height: 680),
                             styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
            w.title = "Voice Flow"
            w.titleVisibility = .hidden
            w.titlebarAppearsTransparent = true
            w.isReleasedWhenClosed = false
            w.contentView = NSHostingView(rootView: MainView(c: controller, store: store))
            w.delegate = self
            w.center()
            w.setFrameAutosaveName("main")
            window = w
        }
        NSApp.setActivationPolicy(.regular)
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    // In the Dock only while the window is open.
    func windowWillClose(_ n: Notification) { NSApp.setActivationPolicy(.accessory) }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ action: Selector, enabled: Bool = true) {
            let i = NSMenuItem(title: title, action: enabled ? action : nil, keyEquivalent: "")
            i.target = self
            menu.addItem(i)
        }
        add("Start Hands-Free Dictation", #selector(handsFree), enabled: controller.phase == .idle)
        add("Paste Last Dictation", #selector(pasteLast), enabled: !store.history.isEmpty)
        add("Copy Last Dictation", #selector(copyLast), enabled: !store.history.isEmpty)
        menu.addItem(.separator())
        controller.updater.check()
        if controller.updater.hasUpdate { add("Update and Restart", #selector(update), enabled: controller.phase == .idle) }
        add("Open Voice Flow", #selector(showWindow))
        menu.addItem(NSMenuItem(title: "Quit Voice Flow", action: #selector(NSApplication.terminate(_:)), keyEquivalent: ""))
    }

    @objc private func handsFree() { controller.startHandsFree() }
    @objc private func update() {
        controller.installUpdate()
        if case .failed = controller.updater.state { showWindow() }
    }
    @objc private func pasteLast() { controller.pasteLast() }
    @objc private func copyLast() { if let t = store.history.first?.text { controller.copy(t) } }

    /// Needed so ⌘C, ⌘V and friends work in the app's own text fields.
    private static func mainMenu() -> NSMenu {
        let main = NSMenu()
        func sub(_ title: String, _ items: [(String, Selector, String)]) {
            let m = NSMenu(title: title)
            for (t, a, k) in items { m.addItem(NSMenuItem(title: t, action: a, keyEquivalent: k)) }
            let i = NSMenuItem()
            i.submenu = m
            main.addItem(i)
        }
        sub("Voice Flow", [("Hide Voice Flow", #selector(NSApplication.hide(_:)), "h"),
                           ("Quit Voice Flow", #selector(NSApplication.terminate(_:)), "q")])
        sub("Edit", [("Undo", Selector(("undo:")), "z"), ("Redo", Selector(("redo:")), "Z"),
                     ("Cut", #selector(NSText.cut(_:)), "x"), ("Copy", #selector(NSText.copy(_:)), "c"),
                     ("Paste", #selector(NSText.paste(_:)), "v"), ("Select All", #selector(NSText.selectAll(_:)), "a")])
        sub("Window", [("Close", #selector(NSWindow.performClose(_:)), "w"), ("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m")])
        return main
    }
}
