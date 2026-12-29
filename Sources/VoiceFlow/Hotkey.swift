import AppKit

/// Decides what key presses mean. No system calls, so it can be tested directly.
struct HotkeyMachine {
    enum Event { case down(Mode), up, mode(Mode), escape, space, otherKey, tapTimeout }
    enum Action: Equatable { case start(Mode), setMode(Mode), lock, finish, cancel, waitForSecondTap, hush }
    enum State: Equatable { case idle, holding(since: TimeInterval), tapped, locked, waitingForRelease }

    private(set) var state = State.idle
    static let tapLength = 0.25

    mutating func handle(_ e: Event, at t: TimeInterval) -> (action: Action?, swallow: Bool) {
        switch (state, e) {
        case (.idle, .down(let mode)):
            state = .holding(since: t)
            return (.start(mode), false)
        case (.holding(let since), .up):
            if t - since < Self.tapLength { state = .tapped; return (.waitForSecondTap, false) }
            state = .idle
            return (.finish, false)
        case (.holding, .mode(let mode)):
            return (.setMode(mode), false)
        case (.holding, .space):
            state = .locked
            return (.lock, true)
        case (.holding, .otherKey):          // the key is being used for a normal shortcut
            state = .waitingForRelease
            return (.cancel, false)
        case (.tapped, .down):
            state = .locked
            return (.lock, false)
        case (.tapped, .tapTimeout), (.tapped, .otherKey), (.tapped, .space):
            state = .idle
            return (.cancel, false)
        case (.locked, .down):
            state = .waitingForRelease
            return (.finish, false)
        case (.holding, .escape):
            state = .waitingForRelease
            return (.cancel, true)
        case (.locked, .escape), (.tapped, .escape):
            state = .idle
            return (.cancel, true)
        case (.waitingForRelease, .up):
            state = .idle
            return (nil, false)
        case (.waitingForRelease, .down(let mode)):   // missed the release
            state = .holding(since: t)
            return (.start(mode), false)
        default:
            return (nil, false)
        }
    }

    mutating func forceLock() { state = .locked }
    mutating func reset() { state = .idle }
}

/// Listens to the keyboard on its own thread, so a busy UI can never slow down typing.
final class HotkeyListener: @unchecked Sendable {
    private let lock = NSLock()
    private var machine = HotkeyMachine()
    private var choice = HotkeyChoice.fn
    private var tap: CFMachPort?
    private var talking = false
    private let onAction: @MainActor (HotkeyMachine.Action) -> Void

    init(onAction: @escaping @MainActor (HotkeyMachine.Action) -> Void) { self.onAction = onAction }

    var isRunning: Bool { lock.withLock { tap != nil } }
    func setChoice(_ c: HotkeyChoice) { lock.withLock { if c != choice { choice = c; machine.reset() } } }
    func forceLock() { lock.withLock { machine.forceLock() } }
    func reset() { lock.withLock { machine.reset() } }
    /// While an answer is being read out, Esc stops it.
    func setTalking(_ on: Bool) { lock.withLock { talking = on } }

    /// Needs Accessibility permission. Returns false until it's granted.
    @discardableResult
    func start() -> Bool {
        if isRunning { return true }
        let mask = CGEventMask(1 << CGEventType.flagsChanged.rawValue | 1 << CGEventType.keyDown.rawValue)
        let me = Unmanaged.passUnretained(self).toOpaque()
        guard let port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap,
                                           eventsOfInterest: mask, callback: { _, type, event, info in
            let listener = Unmanaged<HotkeyListener>.fromOpaque(info!).takeUnretainedValue()
            return listener.receive(type, event) ? nil : Unmanaged.passUnretained(event)
        }, userInfo: me) else { return false }
        lock.withLock { tap = port }
        let thread = Thread {
            CFRunLoopAddSource(CFRunLoopGetCurrent(), CFMachPortCreateRunLoopSource(nil, port, 0), .commonModes)
            CGEvent.tapEnable(tap: port, enable: true)
            CFRunLoopRun()
        }
        thread.name = "hotkey"
        thread.qualityOfService = .userInteractive
        thread.start()
        return true
    }

    private func receive(_ type: CGEventType, _ event: CGEvent) -> Bool {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let tap = lock.withLock({ tap }) { CGEvent.tapEnable(tap: tap, enable: true) }
            return false
        }
        let code = event.getIntegerValueField(.keyboardEventKeycode)
        let key = lock.withLock { choice }
        let mode: Mode = event.flags.contains(.maskControl) ? .edit : event.flags.contains(.maskShift) ? .ask : .dictate
        switch type {
        case .flagsChanged where code == key.keyCode:
            return send(event.flags.rawValue & key.mask != 0 ? .down(mode) : .up)
        case .flagsChanged where mode != .dictate && [59, 62, 56, 60].contains(code):   // control or shift, pressed late
            return send(.mode(mode))
        case .keyDown where code == 53 && lock.withLock({ talking && machine.state == .idle }):
            DispatchQueue.main.async { MainActor.assumeIsolated { self.onAction(.hush) } }
            return true
        case .keyDown:
            return send(code == 53 ? .escape : code == 49 ? .space : .otherKey)
        default:
            return false
        }
    }

    private func send(_ e: HotkeyMachine.Event) -> Bool {
        let (action, swallow) = lock.withLock { machine.handle(e, at: ProcessInfo.processInfo.systemUptime) }
        guard let action else { return swallow }
        if action == .waitForSecondTap {
            DispatchQueue.global(qos: .userInteractive).asyncAfter(deadline: .now() + 0.35) { [weak self] in
                _ = self?.send(.tapTimeout)
            }
        } else {
            DispatchQueue.main.async { MainActor.assumeIsolated { self.onAction(action) } }
        }
        return swallow
    }
}
