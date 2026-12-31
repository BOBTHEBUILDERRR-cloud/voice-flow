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
        for (int i = 0; i < 50 && Keyboard.AnyModifierDown; i++) await Task.Delay(20);
        var saved = Snapshot();
        var data = new DataObject();
        data.SetText(text);
        await Put(data);
        uint mine = GetClipboardSequenceNumber();
        Keyboard.PressCtrlV();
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

    [DllImport("user32.dll")]
    static extern uint GetClipboardSequenceNumber();
}
