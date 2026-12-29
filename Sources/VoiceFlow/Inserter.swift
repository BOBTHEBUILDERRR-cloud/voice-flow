import AppKit
import ApplicationServices

/// Reads from and types into whatever app is in front.
@MainActor
enum Inserter {
    struct Target {
        var name = "Unknown"
        var bundleID = ""
        var windowTitle = ""
        var category: AppCategory { .detect(bundleID: bundleID, windowTitle: windowTitle) }
    }

    static func frontTarget() -> Target {
        guard let app = NSWorkspace.shared.frontmostApplication else { return Target() }
        var t = Target(name: app.localizedName ?? "Unknown", bundleID: app.bundleIdentifier ?? "")
        guard app.processIdentifier != getpid() else { return t }
        let ax = AXUIElementCreateApplication(app.processIdentifier)
        AXUIElementSetMessagingTimeout(ax, 0.25)
        if let window: AXUIElement = copy(ax, kAXFocusedWindowAttribute) {
            AXUIElementSetMessagingTimeout(window, 0.25)
            t.windowTitle = copy(window, kAXTitleAttribute) ?? ""
        }
        return t
    }

    private static func copy<T>(_ e: AXUIElement, _ attribute: String) -> T? {
        var v: CFTypeRef?
        guard AXUIElementCopyAttributeValue(e, attribute as CFString, &v) == .success else { return nil }
        return v as? T
    }

    private static func focusedElement() -> AXUIElement? {
        guard let app = NSWorkspace.shared.frontmostApplication, app.processIdentifier != getpid() else { return nil }
        let ax = AXUIElementCreateApplication(app.processIdentifier)
        AXUIElementSetMessagingTimeout(ax, 0.25)
        let e: AXUIElement? = copy(ax, kAXFocusedUIElementAttribute)
        if let e { AXUIElementSetMessagingTimeout(e, 0.25) }
        return e
    }

    /// The character just before the cursor, when the app exposes it.
    private static func characterBeforeCursor() -> Character? {
        guard let e = focusedElement() else { return nil }
        var v: CFTypeRef?
        guard AXUIElementCopyAttributeValue(e, kAXSelectedTextRangeAttribute as CFString, &v) == .success,
              let v, CFGetTypeID(v) == AXValueGetTypeID() else { return nil }
        var r = CFRange()
        guard AXValueGetValue(v as! AXValue, .cfRange, &r), r.location > 0 else { return nil }
        var before = CFRange(location: r.location - 1, length: 1)
        guard let arg = AXValueCreate(.cfRange, &before) else { return nil }
        var out: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(e, kAXStringForRangeParameterizedAttribute as CFString, arg, &out) == .success
        else { return nil }
        return (out as? String)?.last
    }

    /// Selected text the app reports itself. Never touches the clipboard.
    static func visibleSelection() -> String? {
        guard let e = focusedElement(), let s: String = copy(e, kAXSelectedTextAttribute), !s.isEmpty else { return nil }
        return s
    }

    /// Selected text, first through Accessibility and then by copying.
    static func selectedText() async -> String? {
        if let s = visibleSelection() { return s }
        let board = NSPasteboard.general
        let saved = snapshot(board)
        let before = board.changeCount
        press(8)                                   // ⌘C
        for _ in 0..<15 {
            try? await Task.sleep(for: .milliseconds(20))
            if board.changeCount != before { break }
        }
        guard board.changeCount != before else { return nil }
        let s = board.string(forType: .string)
        restore(saved, to: board)
        return s?.isEmpty == false ? s : nil
    }

    /// Pastes the text, then puts the person's clipboard back.
    static func insert(_ text: String, spaced: Bool = true) async {
        var text = text
        if spaced, let c = characterBeforeCursor(), !c.isWhitespace, !"([{\"'“‘/@#".contains(c),
           let f = text.first, f.isLetter || f.isNumber { text = " " + text }
        let board = NSPasteboard.general
        let saved = snapshot(board)
        board.clearContents()
        let item = NSPasteboardItem()
        item.setString(text, forType: .string)
        // Asks clipboard managers not to keep it.
        item.setString("", forType: NSPasteboard.PasteboardType("org.nspasteboard.TransientType"))
        board.writeObjects([item])
        let mine = board.changeCount
        press(9)                                   // ⌘V
        try? await Task.sleep(for: .milliseconds(500))
        if board.changeCount == mine { restore(saved, to: board) }
    }

    private static func snapshot(_ b: NSPasteboard) -> [NSPasteboardItem] {
        (b.pasteboardItems ?? []).map { old in
            let new = NSPasteboardItem()
            for t in old.types { if let d = old.data(forType: t) { new.setData(d, forType: t) } }
            return new
        }
    }

    private static func restore(_ items: [NSPasteboardItem], to b: NSPasteboard) {
        b.clearContents()
        if !items.isEmpty { b.writeObjects(items) }
    }

    private static func press(_ key: CGKeyCode) {
        let source = CGEventSource(stateID: .privateState)
        for down in [true, false] {
            let e = CGEvent(keyboardEventSource: source, virtualKey: key, keyDown: down)
            e?.flags = .maskCommand
            e?.post(tap: .cghidEventTap)
        }
    }
}
