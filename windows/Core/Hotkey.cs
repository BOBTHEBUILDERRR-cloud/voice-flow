namespace VoiceFlow;

public enum Modifier { RightCtrl, RightAlt, RightShift, Ctrl, Alt, Shift, Win }

/// <summary>The keys that start a dictation: a modifier and an action key. Key is a Windows key code, or 0 for the modifier alone.</summary>
public sealed record Hotkey(Modifier Modifier = Modifier.RightCtrl, int Key = 0)
{
    public const int Esc = 0x1B, SpaceBar = 0x20;

    public static bool IsModifierKey(int key) => key is >= 0x10 and <= 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5;

    /// <summary>The physical keys that count as this modifier.</summary>
    public int[] ModifierKeys => Modifier switch
    {
        Modifier.RightCtrl => [0xA3],
        Modifier.RightAlt => [0xA5],
        Modifier.RightShift => [0xA1],
        Modifier.Ctrl => [0xA2, 0xA3],
        Modifier.Alt => [0xA4, 0xA5],
        Modifier.Shift => [0xA0, 0xA1],
        _ => [0x5B, 0x5C],
    };

    /// <summary>Letting go of Alt or Windows on its own opens a menu, unless another key was seen in between.</summary>
    public bool OpensMenu => Modifier is Modifier.Alt or Modifier.RightAlt or Modifier.Win;

    public static string Label(Modifier m) => m switch
    {
        Modifier.RightCtrl => "Right Ctrl",
        Modifier.RightAlt => "Right Alt",
        Modifier.RightShift => "Right Shift",
        Modifier.Win => "Windows",
        _ => m.ToString(),
    };

    /// <summary>Why this combination can't be used, or null if it's fine.</summary>
    public string? Problem
    {
        get
        {
            bool types = Key is SpaceBar or >= 0x30 and <= 0x5A or >= 0x60 and <= 0x6F or >= 0xBA and <= 0xE2;
            if (!Enum.IsDefined(Modifier) || Key is < 0 or > 0xFE || IsModifierKey(Key)) return "Pick a different action key.";
            if (Key == Esc) return "Esc is used to cancel. Pick a different action key.";
            if (Key == 0 && Modifier is not (Modifier.RightCtrl or Modifier.RightAlt or Modifier.RightShift))
                return $"{Label(Modifier)} needs an action key. Only the right-side keys work alone.";
            if (Modifier is Modifier.Shift or Modifier.RightShift && types) return "Shift with that key would get in the way of typing. Try a key like F8.";
            if (Modifier == Modifier.Win && Key == 'L') return "Windows + L always locks the PC. Pick a different action key.";
            if (Modifier is Modifier.Ctrl or Modifier.RightCtrl && Key is 'V' or 'C') return "That's copy or paste. Pick a different action key.";
            return null;
        }
    }
}

/// <summary>
/// Turns raw key presses into hotkey events. No system calls, so it can be tested directly.
/// isDown reports whether a key is physically held.
/// </summary>
public sealed class HotkeyInput(Func<int, bool> isDown)
{
    static readonly int[] AllModifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    readonly HotkeyMachine machine = new();
    Hotkey hotkey = new();
    bool held;              // the last key of the combination is down
    bool released;          // the modifier was let go first, so the release was already reported
    double lastDown;

    public Hotkey Hotkey { get => hotkey; set { hotkey = value; held = false; machine.Reset(); } }
    public void Reset() => machine.Reset();
    public HotkeyAction TapTimeout(double at) => machine.Handle(KeyEvent.TapTimeout, at).Action;

    /// <summary>Swallow means other apps should never see this key press.</summary>
    public (HotkeyAction Action, bool Swallow) Handle(int key, bool down, double at)
    {
        bool combo = hotkey.Key != 0;
        bool isModifier = hotkey.ModifierKeys.Contains(key);
        if (combo ? key == hotkey.Key : isModifier)
        {
            if (!down)
            {
                if (!held) return default;
                held = false;
                return (released ? HotkeyAction.None : machine.Handle(KeyEvent.Up, at).Action, combo);
            }
            // Windows repeats a held key. A long gap means the release was missed, so it's a new press.
            bool repeat = held && at - lastDown < 1.2;
            lastDown = at;
            if (repeat) return (HotkeyAction.None, combo);
            held = false;
            if (!combo || OnlyModifierDown())
            {
                held = true;
                released = false;
                return (machine.Handle(KeyEvent.Down, at).Action, combo);
            }
        }
        else if (combo && isModifier && !down && held && !released && !hotkey.ModifierKeys.Any(k => k != key && isDown(k)))
        {
            released = true;
            return (machine.Handle(KeyEvent.Up, at).Action, false);
        }
        if (!down || Hotkey.IsModifierKey(key)) return default;
        return machine.Handle(key == Hotkey.Esc ? KeyEvent.Escape : key == Hotkey.SpaceBar ? KeyEvent.Space : KeyEvent.OtherKey, at);
    }

    /// <summary>Ctrl+Shift+Space is a different shortcut from Ctrl+Space.</summary>
    bool OnlyModifierDown()
    {
        var mine = hotkey.ModifierKeys;
        if (!mine.Any(isDown)) return false;
        // Right Alt is AltGr on many keyboards, which Windows reports as Left Ctrl + Right Alt.
        bool altGr = hotkey.Modifier is Modifier.RightAlt or Modifier.Alt && isDown(0xA5);
        return !AllModifiers.Any(k => !mine.Contains(k) && !(altGr && k == 0xA2) && isDown(k));
    }
}
