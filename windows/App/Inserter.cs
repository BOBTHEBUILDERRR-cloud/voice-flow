using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace VoiceFlow;

/// <summary>Pastes into whatever app is in front. Call it from the window's thread.</summary>
static class Inserter
{
    /// <summary>Pastes the text, then puts the person's clipboard back.</summary>
    public static async Task Insert(string text)
    {
        // A modifier that's still down would turn Ctrl+V into a different shortcut.
        for (int i = 0; i < 50 && AnyModifierDown(); i++) await Task.Delay(20);
        var saved = Snapshot();
        var data = new DataObject();
        data.SetText(text);
        await Put(data);
        uint mine = GetClipboardSequenceNumber();
        PressCtrlV();
        await Task.Delay(500);
        // Leave it alone if something else was copied in the meantime.
        if (GetClipboardSequenceNumber() != mine) return;
        if (saved.GetFormats(false).Length > 0) await Put(saved); else Clipboard.Clear();
    }

    static async Task Put(DataObject data)
    {
        // Keeps dictation out of the Win+V history and cloud clipboard.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        for (int tries = 0; ; tries++)
        {
            try { Clipboard.SetDataObject(data, true); return; }
            catch (ExternalException) when (tries < 10) { }     // another app has the clipboard open
            await Task.Delay(30);
        }
    }

    static DataObject Snapshot()
    {
        var copy = new DataObject();
        try
        {
            if (Clipboard.GetDataObject() is not { } old) return copy;
            foreach (var format in old.GetFormats(false))
            {
                // Some apps offer formats that can't be read back. Keep the ones that can.
                try { if (old.GetData(format, false) is { } d) copy.SetData(format, d, false); }
                catch (Exception e) when (e is ExternalException or NotSupportedException or OutOfMemoryException) { }
            }
        }
        catch (ExternalException) { }
        return copy;
    }

    static bool AnyModifierDown() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);

    static void PressCtrlV()
    {
        Input[] keys = [Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true)];
        if (SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) != keys.Length)
            throw new InvalidOperationException("Windows blocked the paste.");
    }

    static Input Key(ushort key, bool up) => new() { Type = 1, Key = key, Flags = up ? 2u : 0u, Extra = HotkeyListener.OwnKeys };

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
    [DllImport("user32.dll")]
    static extern uint GetClipboardSequenceNumber();
}
