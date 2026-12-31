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
        await Keyboard.ModifiersUp();
        var saved = Snapshot();
        var data = new DataObject();
        data.SetText(text);
        await Put(data);
        uint mine = GetClipboardSequenceNumber();
        Keyboard.PressCtrl('V');
        await Task.Delay(500);
        // Leave it alone if something else was copied in the meantime.
        if (GetClipboardSequenceNumber() != mine) return;
        if (saved.GetFormats(false).Length > 0) await Put(saved); else Clipboard.Clear();
    }

    /// <summary>Copies the selection and puts the clipboard back. Null when nothing is selected.</summary>
    public static async Task<string?> SelectedText()
    {
        await Keyboard.ModifiersUp();
        var saved = Snapshot();
        uint before = GetClipboardSequenceNumber();
        Keyboard.PressCtrl('C');
        for (int i = 0; i < 30 && GetClipboardSequenceNumber() == before; i++) await Task.Delay(20);
        if (GetClipboardSequenceNumber() == before) return null;
        await Task.Delay(40);
        string? text = null;
        for (int tries = 0; tries < 10; tries++)
        {
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; break; }
            catch (ExternalException) { await Task.Delay(30); }
        }
        if (saved.GetFormats(false).Length > 0) await Put(saved); else Clipboard.Clear();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Puts text on the clipboard to stay.</summary>
    public static bool Copy(string text)
    {
        try { Clipboard.SetDataObject(text, true); return true; } catch (ExternalException) { return false; }
    }

    public static string ClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (ExternalException) { return ""; }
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
