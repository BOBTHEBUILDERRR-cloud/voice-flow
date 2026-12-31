using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceFlow;

/// <summary>
/// Watches the keyboard for the hotkey on its own thread, so a busy window can never slow down typing.
/// Windows sends no keys here while an app running as administrator is in front.
/// </summary>
sealed class HotkeyListener
{
    readonly object gate = new();
    readonly HotkeyInput input = new(Keyboard.IsDown);
    readonly Action<HotkeyAction, Mode> onAction;
    readonly HookProc proc;             // kept here so it isn't garbage collected while Windows uses it
    volatile bool paused;
    /// <summary>Called when Esc is pressed while no dictation is running.</summary>
    public Action? OnEscape { get; set; }

    /// <summary>onAction is called on a background thread.</summary>
    public HotkeyListener(Action<HotkeyAction, Mode> onAction) { this.onAction = onAction; proc = Receive; }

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

    /// <summary>While paused every key goes through untouched, so a new hotkey can be chosen.</summary>
    public bool Paused { set { paused = value; Reset(); } }
    public Hotkey Hotkey { set { lock (gate) input.Hotkey = value; } }
    public void Reset() { lock (gate) input.Reset(); }
    /// <summary>Started by clicking instead of holding the key.</summary>
    public void ForceLock() { lock (gate) input.ForceLock(); }

    nint Receive(int code, nint message, ref KeyInfo key)
    {
        if (code >= 0 && !paused && key.Extra != Keyboard.OwnKeys && Interpret((int)key.Key, message is 0x100 or 0x104)) return 1;
        return CallNextHookEx(0, code, message, ref key);
    }

    bool Interpret(int key, bool down)
    {
        HotkeyAction action;
        bool swallow, opensMenu;
        Mode mode;
        lock (gate)
        {
            (action, swallow) = input.Handle(key, down, Now);
            opensMenu = input.Hotkey.OpensMenu;
            mode = input.Mode;
        }
        // Every press of the hotkey gives one of these. The harmless key stops Alt or Windows opening a menu.
        if (opensMenu && down && action is (HotkeyAction.Start or HotkeyAction.Lock or HotkeyAction.Finish)) Keyboard.PressNothing();
        if (action == HotkeyAction.WaitForSecondTap) _ = Task.Delay(350).ContinueWith(_ => TapTimeout());
        else if (action != HotkeyAction.None) onAction(action, mode);
        else if (down && key == Hotkey.Esc) OnEscape?.Invoke();
        return swallow;
    }

    void TapTimeout()
    {
        HotkeyAction action;
        lock (gate) action = input.TapTimeout(Now);
        if (action != HotkeyAction.None) onAction(action, Mode.Dictate);
    }

    static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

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
