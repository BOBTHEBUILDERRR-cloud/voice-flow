using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceFlow;

/// <summary>
/// Watches the keyboard for Right Ctrl on its own thread, so a busy window can never slow down typing.
/// Windows sends no keys here while an app running as administrator is in front.
/// </summary>
sealed class HotkeyListener
{
    const int RightCtrl = 0xA3, Esc = 0x1B, SpaceBar = 0x20;
    /// <summary>Marks the key presses Voice Flow sends itself.</summary>
    public const nint OwnKeys = 0x564F4943;

    readonly object gate = new();
    readonly HotkeyMachine machine = new();
    readonly Action<HotkeyAction> onAction;
    readonly HookProc proc;             // kept here so it isn't garbage collected while Windows uses it
    bool held;
    double lastDown;

    /// <summary>onAction is called on a background thread.</summary>
    public HotkeyListener(Action<HotkeyAction> onAction) { this.onAction = onAction; proc = Receive; }

    public void Start()
    {
        var started = new TaskCompletionSource();
        new Thread(() =>
        {
            if (SetWindowsHookEx(13, proc, GetModuleHandle(null), 0) == 0)
            {
                started.SetException(new Win32Exception());
                return;
            }
            started.SetResult();
            while (GetMessage(out _, 0, 0, 0) > 0) { }
        }) { IsBackground = true, Name = "hotkey", Priority = ThreadPriority.Highest }.Start();
        started.Task.GetAwaiter().GetResult();
    }

    public void Reset() { lock (gate) machine.Reset(); }

    nint Receive(int code, nint message, ref KeyInfo key)
    {
        if (code >= 0 && key.Extra != OwnKeys && Interpret(message is 0x100 or 0x104, (int)key.Key)) return 1;
        return CallNextHookEx(0, code, message, ref key);
    }

    bool Interpret(bool down, int key)
    {
        if (key == RightCtrl)
        {
            if (!down) { held = false; return Send(KeyEvent.Up); }
            // Windows repeats a held key. A long gap means the release was missed, so it's a new press.
            double now = Now;
            bool repeat = held && now - lastDown < 1.2;
            held = true;
            lastDown = now;
            return !repeat && Send(KeyEvent.Down);
        }
        if (!down || key is >= 0xA0 and <= 0xA5 or 0x5B or 0x5C) return false;      // Shift, Ctrl, Alt, Windows
        return Send(key == Esc ? KeyEvent.Escape : key == SpaceBar ? KeyEvent.Space : KeyEvent.OtherKey);
    }

    static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    bool Send(KeyEvent e)
    {
        HotkeyAction action;
        bool swallow;
        lock (gate) (action, swallow) = machine.Handle(e, Now);
        if (action == HotkeyAction.WaitForSecondTap) _ = Task.Delay(350).ContinueWith(_ => Send(KeyEvent.TapTimeout));
        else if (action != HotkeyAction.None) onAction(action);
        return swallow;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyInfo { public uint Key, Scan, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; }
    delegate nint HookProc(int code, nint message, ref KeyInfo key);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    static extern nint SetWindowsHookEx(int type, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")]
    static extern nint CallNextHookEx(nint hook, int code, nint message, ref KeyInfo key);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    static extern int GetMessage(out Msg message, nint window, uint min, uint max);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    static extern nint GetModuleHandle(string? name);
}
