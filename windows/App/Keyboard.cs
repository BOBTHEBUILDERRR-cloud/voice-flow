using System.Runtime.InteropServices;
using System.Text;

namespace VoiceFlow;

/// <summary>Reads, names and presses keys.</summary>
static class Keyboard
{
    /// <summary>Marks the key presses Voice Flow sends itself.</summary>
    public const nint OwnKeys = 0x564F4943;

    public static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public static bool AnyModifierDown => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(IsDown);

    public static void PressCtrl(char letter)
    {
        if (!Press(Key(0x11, false), Key(letter, false), Key(letter, true), Key(0x11, true)))
            throw new FlowException("Windows blocked that. Apps running as administrator can't be typed into.");
    }
    public static void PressEnter() => Press(Key(0x0D, false), Key(0x0D, true));

    /// <summary>A modifier that's still down would turn a shortcut into a different one.</summary>
    public static async Task ModifiersUp() { for (int i = 0; i < 50 && AnyModifierDown; i++) await Task.Delay(20); }

    /// <summary>A key code no keyboard has, so apps ignore it.</summary>
    public static void PressNothing() => Press(Key(0xE8, false), Key(0xE8, true));

    public static string Describe(Hotkey h) => h.Key == 0 ? Hotkey.Label(h.Modifier) : $"{Hotkey.Label(h.Modifier)} + {Name(h.Key)}";

    /// <summary>What's printed on the key, for the person's own keyboard layout.</summary>
    public static string Name(int key)
    {
        // Arrows, Home, Insert and so on share scan codes with the number pad and need this bit to tell them apart.
        bool extended = key is >= 0x21 and <= 0x2E or 0x5D or 0x6F or 0x90;
        var name = new StringBuilder(64);
        int where = (int)MapVirtualKey((uint)key, 0) << 16 | (extended ? 1 << 24 : 0);
        return GetKeyNameText(where, name, name.Capacity) > 0 ? name.ToString() : $"Key {key}";
    }

    /// <summary>For the self-test: presses that look like the person's own.</summary>
    public static void Pretend(int key, bool up) => Press(Key((ushort)key, up) with { Extra = 0 });

    static bool Press(params Input[] keys) => SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) == keys.Length;
    static Input Key(ushort key, bool up) => new() { Type = 1, Key = key, Flags = up ? 2u : 0u, Extra = OwnKeys };

    /// <summary>INPUT for a keyboard event. 40 bytes on 64-bit Windows, sized by its mouse variant.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Time;
        [FieldOffset(24)] public nint Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", EntryPoint = "GetKeyNameTextW", CharSet = CharSet.Unicode)]
    static extern int GetKeyNameText(int where, StringBuilder name, int size);
}
